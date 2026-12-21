#![cfg(windows)]

//! Starts the built backend as a real process and talks to it over its pipe
//! the way the host does: a host-role client that answers the backend's
//! `host.*` requests.

mod common;

use common::{text, TestRepo};
use serde_json::json;
use sumafile_plugin_test_host::TestHost;
use tokio::process::Command;

#[tokio::test(flavor = "multi_thread", worker_threads = 2)]
async fn backend_process_serves_status_and_decorations() {
    let repo = TestRepo::new();
    // One commit first: an unborn branch reports no branch name ("## No commits yet on main"), as 1.0.4 did.
    repo.write("seed.txt", "seed\n");
    repo.commit_all("seed");
    repo.write("a.txt", "one\n");
    let plain = repo.temp.path().join("plain");
    std::fs::create_dir_all(&plain).unwrap();
    let mut command = Command::new(env!("CARGO_BIN_EXE_sumafile-git-backend"));
    command.envs(repo.env());
    let mut host = TestHost::launch(command, &repo.data, include_str!("../../plugin.json")).await;

    let status = host
        .ok("repo.status", json!({ "path": text(&repo.root) }))
        .await;
    assert_eq!(status["is_repo"], true, "{status}");
    assert_eq!(status["root"], text(&repo.root));
    assert_eq!(status["branch"], "main");
    assert_eq!(status["untracked"], 1);
    assert_eq!(
        status["changes"][0]["absolute_path"],
        text(&repo.path("a.txt"))
    );

    let decorations = host
        .ok("repo.decorations", json!({ "folder": text(&plain) }))
        .await;
    assert_eq!(
        decorations,
        json!({ "in_repository": false, "root": null, "rows": [] })
    );

    host.assert_exits_after_disconnect().await;
}
