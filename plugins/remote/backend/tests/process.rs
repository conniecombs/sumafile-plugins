#![cfg(windows)]

//! Starts the built backend as a real process and talks to it over its pipe
//! the way the host does: a host-role client that answers the backend's
//! `host.*` requests and records them and the events it receives.

mod common;

use std::path::Path;

use serde_json::{json, Value};
use sha2::{Digest, Sha256};
use sumafile_plugin_test_host::TestHost;
use sumafile_remote_backend::secrets::{RemoteSecret, RemoteSecretStore, WindowsRemoteSecretStore};
use sumafile_remote_test_server::{write_legacy_metadata_db, TestServer};
use tokio::process::Command;

async fn launch(data_dir: &Path, metadata_db: &Path) -> TestHost {
    let mut command = Command::new(env!("CARGO_BIN_EXE_sumafile-remote-backend"));
    command.env("SIMPLEFILE_METADATA_DB", metadata_db);
    TestHost::launch(command, data_dir, include_str!("../../plugin.json")).await
}

fn sha256(path: &Path) -> Vec<u8> {
    Sha256::digest(std::fs::read(path).unwrap()).to_vec()
}

#[tokio::test(flavor = "multi_thread", worker_threads = 2)]
async fn backend_process_serves_profiles_sessions_listing_and_a_transfer() {
    let remote = tempfile::tempdir().unwrap();
    std::fs::write(remote.path().join("listed.txt"), b"listed").unwrap();
    let server = TestServer::start(remote.path().to_path_buf())
        .await
        .unwrap();
    let info = server.info().clone();
    let temp = tempfile::tempdir().unwrap();
    let data_dir = temp.path().join("data");
    let local = temp.path().join("local");
    std::fs::create_dir_all(&local).unwrap();
    let bytes = common::pattern(512 * 1024);
    std::fs::write(local.join("upload.bin"), &bytes).unwrap();
    let mut host = launch(&data_dir, &temp.path().join("none.db")).await;

    let saved = host
        .ok(
            "profiles.save",
            json!({ "profile": common::server_profile(&info) }),
        )
        .await;
    let target = saved["credential_target"].as_str().unwrap().to_string();
    let session = host
        .ok(
            "session.connect",
            json!({ "profileId": saved["id"], "secret": info.password }),
        )
        .await;
    let session_id = session["session_id"].as_str().unwrap().to_string();
    let listing = host
        .ok(
            "fs.list",
            json!({ "remoteSessionId": session_id, "path": "/" }),
        )
        .await;
    assert_eq!(listing["entries"][0]["name"], "listed.txt", "{listing}");

    let outcome = host
        .ok(
            "transfer.run",
            json!({
                "remoteSessionId": session_id,
                "direction": "upload",
                "sources": [local.join("upload.bin")],
                "destination": "/",
                "conflictAction": "replace",
                "operationId": "op-process-upload"
            }),
        )
        .await;
    assert_eq!(outcome["retry_sources"], json!([]), "{outcome}");
    assert_eq!(
        std::fs::read(remote.path().join("upload.bin")).unwrap(),
        bytes
    );
    let calls = host.host_calls();
    for method in [
        "host.progress_begin",
        "host.progress_report",
        "host.progress_complete",
    ] {
        assert!(calls.iter().any(|call| call == method), "{calls:?}");
    }
    assert!(host
        .event_names()
        .iter()
        .any(|name| name == "remote.transfer-progress"));

    host.ok("profiles.delete", json!({ "profileId": saved["id"] }))
        .await;
    assert_eq!(host.ok("profiles.list", Value::Null).await, json!([]));
    host.assert_exits_after_disconnect().await;
    // No secret was ever given to profiles.save: nothing was written.
    assert_eq!(WindowsRemoteSecretStore.read_secret(&target).unwrap(), None);
    server.stop().await;
}

#[tokio::test(flavor = "multi_thread", worker_threads = 2)]
async fn backend_process_imports_a_1_0_4_profile_and_connects_with_its_saved_password() {
    let remote = tempfile::tempdir().unwrap();
    std::fs::write(remote.path().join("from-1.0.4.txt"), b"kept").unwrap();
    let server = TestServer::start(remote.path().to_path_buf())
        .await
        .unwrap();
    let info = server.info().clone();
    let target = format!("SumaFile.Remote.test-{}", common::random_hex());
    assert_eq!(
        WindowsRemoteSecretStore.read_secret(&target).unwrap(),
        None,
        "a new target"
    );
    let _guard = common::DeleteCredentialOnDrop(target.clone());
    // Written as 1.0.4 wrote it: "password" 0x00 <value>.
    WindowsRemoteSecretStore
        .write_secret(&target, &RemoteSecret::Password(info.password.clone()))
        .unwrap();
    let temp = tempfile::tempdir().unwrap();
    let legacy = temp.path().join("metadata.db");
    let row = info.legacy_profile("legacy-upgrade", &target);
    write_legacy_metadata_db(&legacy, std::slice::from_ref(&row), None).unwrap();
    let legacy_hash = sha256(&legacy);
    let mut host = launch(&temp.path().join("data"), &legacy).await;

    let profiles = host.ok("profiles.list", Value::Null).await;
    assert_eq!(
        profiles,
        json!([{
            "id": "legacy-upgrade",
            "name": row.name,
            "protocol": "sftp",
            "host": "127.0.0.1",
            "port": info.port,
            "username": info.user,
            "root_path": "/",
            "auth_kind": "password",
            "insecure_plain_ftp": false,
            "passive_mode": true,
            "credential_target": target,
            "private_key_path": null,
            "trusted_host_fingerprint": info.fingerprint
        }])
    );
    assert!(
        host.event_names()
            .iter()
            .any(|name| name == "remote.profiles-changed"),
        "{:?}",
        host.event_names()
    );

    let session = host
        .ok("session.connect", json!({ "profileId": "legacy-upgrade" }))
        .await;
    let listing = host
        .ok(
            "fs.list",
            json!({ "remoteSessionId": session["session_id"], "path": "/" }),
        )
        .await;
    assert_eq!(listing["entries"][0]["name"], "from-1.0.4.txt", "{listing}");

    host.assert_exits_after_disconnect().await;
    assert_eq!(
        sha256(&legacy),
        legacy_hash,
        "the legacy database is unchanged"
    );
    server.stop().await;
}
