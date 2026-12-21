//! Windows test host for a real backend process. Callers configure the executable
//! and its isolated environment. The host owns the child and both pipe tasks.
#![cfg(windows)]

use std::path::Path;
use std::sync::{Arc, Mutex};
use std::time::Duration;

use serde_json::{json, Value};
use tokio::io::{AsyncReadExt, AsyncWriteExt, ReadHalf};
use tokio::net::windows::named_pipe::{ClientOptions, NamedPipeClient};
use tokio::process::{Child, Command};
use tokio::sync::mpsc;
use tokio::task::JoinSet;

#[derive(Default)]
struct Observations {
    calls: Vec<String>,
    events: Vec<String>,
}

pub struct TestHost {
    child: Child,
    tasks: JoinSet<()>,
    outbound: mpsc::UnboundedSender<Value>,
    replies: mpsc::UnboundedReceiver<Value>,
    observed: Arc<Mutex<Observations>>,
    next_id: u64,
}

async fn read_message(reader: &mut ReadHalf<NamedPipeClient>) -> Option<Value> {
    let mut header = [0u8; 4];
    reader.read_exact(&mut header).await.ok()?;
    let length = simplefile_ipc::frame::decode_length(header).unwrap() as usize;
    let mut payload = vec![0u8; length];
    reader.read_exact(&mut payload).await.unwrap();
    Some(serde_json::from_slice(&payload).unwrap())
}

impl TestHost {
    /// Launch a backend and check its identity against its shipping manifest.
    pub async fn launch(mut command: Command, data_dir: &Path, manifest: &str) -> Self {
        let manifest: Value = serde_json::from_str(manifest).unwrap();
        let plugin_id = manifest["id"].as_str().unwrap();
        let version = manifest["version"].as_str().unwrap();
        let pipe_name = format!(
            "sumafile-test-{}-{:016x}",
            std::process::id(),
            getrandom::u64().unwrap()
        );
        let mut child = command
            .args(["--pipe-name", &pipe_name, "--data-dir"])
            .arg(data_dir)
            .kill_on_drop(true)
            .spawn()
            .unwrap();
        let path = format!(r"\\.\pipe\{pipe_name}");
        let client = tokio::time::timeout(Duration::from_secs(10), async {
            loop {
                if let Ok(pipe) = ClientOptions::new().open(&path) {
                    return pipe;
                }
                if let Some(status) = child.try_wait().unwrap() {
                    panic!("{plugin_id} exited before opening its pipe: {status}");
                }
                tokio::time::sleep(Duration::from_millis(10)).await;
            }
        })
        .await
        .unwrap_or_else(|_| panic!("{plugin_id} pipe never appeared"));
        let mut host = Self::start(child, client);
        // Keep exercising the older host and SDK handshake used by both suites.
        let reply = host
            .ok(
                "plugin.handshake",
                json!({
                    "client": "sumafile-host",
                    "pluginId": plugin_id,
                    "hostVersion": "1.0.4",
                    "sdkVersion": "1.0.0"
                }),
            )
            .await;
        assert_eq!(reply["pluginId"], plugin_id);
        assert_eq!(reply["pluginVersion"], version);
        host
    }

    fn start(child: Child, client: NamedPipeClient) -> Self {
        let (mut reader, mut writer) = tokio::io::split(client);
        let (outbound, mut messages) = mpsc::unbounded_channel::<Value>();
        let (responses, replies) = mpsc::unbounded_channel();
        let observed = Arc::new(Mutex::new(Observations::default()));
        let mut tasks = JoinSet::new();
        tasks.spawn(async move {
            while let Some(message) = messages.recv().await {
                let frame =
                    simplefile_ipc::frame::encode_frame(&serde_json::to_vec(&message).unwrap())
                        .unwrap();
                if writer.write_all(&frame).await.is_err() || writer.flush().await.is_err() {
                    break;
                }
            }
        });

        // Backends can call the host while a test is waiting for a reply.
        let sender = outbound.clone();
        let log = observed.clone();
        tasks.spawn(async move {
            let mut operations = 0;
            while let Some(message) = read_message(&mut reader).await {
                let method = message.get("method").and_then(Value::as_str);
                let id = message.get("id").filter(|id| !id.is_null());
                match (method, id) {
                    (Some(method), Some(id)) => {
                        log.lock().unwrap().calls.push(method.into());
                        let result = match method {
                            "host.get_settings" => json!({ "values": {} }),
                            "host.progress_begin" => {
                                operations += 1;
                                json!({ "operationId": format!("host-op-{operations}") })
                            }
                            _ => Value::Null,
                        };
                        if sender
                            .send(json!({ "jsonrpc": "2.0", "id": id, "result": result }))
                            .is_err()
                        {
                            break;
                        }
                    }
                    (Some(method), None) => log.lock().unwrap().events.push(method.into()),
                    (None, Some(_)) => {
                        if responses.send(message).is_err() {
                            break;
                        }
                    }
                    (None, None) => panic!("malformed backend message: {message}"),
                }
            }
        });
        Self {
            child,
            tasks,
            outbound,
            replies,
            observed,
            next_id: 0,
        }
    }

    /// Tests issue one request at a time. Reject a stale or out-of-order reply.
    pub async fn ok(&mut self, method: &str, params: Value) -> Value {
        self.next_id += 1;
        self.outbound
            .send(json!({
                "jsonrpc": "2.0", "id": self.next_id, "method": method, "params": params
            }))
            .unwrap();
        let reply = tokio::time::timeout(Duration::from_secs(30), self.replies.recv())
            .await
            .unwrap_or_else(|_| panic!("timed out waiting for {method}"))
            .unwrap_or_else(|| panic!("backend disconnected during {method}"));
        assert_eq!(reply["id"], self.next_id, "{method}: {reply}");
        assert!(reply.get("error").is_none(), "{method}: {reply}");
        reply["result"].clone()
    }

    pub fn host_calls(&self) -> Vec<String> {
        self.observed.lock().unwrap().calls.clone()
    }

    pub fn event_names(&self) -> Vec<String> {
        self.observed.lock().unwrap().events.clone()
    }

    /// Closing both pipe halves must make the backend exit on its own.
    pub async fn assert_exits_after_disconnect(mut self) {
        self.tasks.abort_all();
        while let Some(result) = self.tasks.join_next().await {
            if let Err(error) = result {
                assert!(error.is_cancelled(), "pipe task failed: {error}");
            }
        }
        let status = tokio::time::timeout(Duration::from_secs(10), self.child.wait())
            .await
            .expect("backend did not exit within 10 s of the disconnect")
            .unwrap();
        assert!(status.success(), "backend exit status {status}");
    }
}
