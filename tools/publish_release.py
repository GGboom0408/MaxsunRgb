"""Publish v1.1.1 through the GitHub API. Token comes only from GH_TOKEN.

The script verifies the remote branch precondition, uploads the complete
tracked source tree as Git objects, advances main without force, creates the
release and finally downloads the uploaded attachment to verify its SHA-256.
"""
from __future__ import annotations

import base64
import hashlib
import json
import os
import sys
import urllib.error
import urllib.request
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
OWNER = os.environ.get("GITHUB_OWNER", "GGboom0408")
REPO = "MaxsunRgb"
API = f"https://api.github.com/repos/{OWNER}/{REPO}"
VERSION = "1.1.1"
TAG = f"v{VERSION}"
PACKAGE = f"MaxsunRgb-{VERSION}.zip"
ARCHIVE = ROOT / "dist" / PACKAGE
NOTES = ROOT / "docs" / f"release-notes-{TAG}.md"
STATE = ROOT / ".test-runs" / "publish-state.json"
EXPECTED_HEAD = "a033d1dae004fb44dac99aa1b5cc7476e9ba7de6"
TOKEN = os.environ["GH_TOKEN"]


def call(method: str, url: str, data=None, raw: bytes | None = None, ctype="application/json"):
    body = raw if raw is not None else (json.dumps(data, ensure_ascii=False).encode("utf-8") if data is not None else None)
    req = urllib.request.Request(url, data=body, method=method)
    req.add_header("Authorization", "Bearer " + TOKEN)
    req.add_header("Accept", "application/vnd.github+json")
    req.add_header("User-Agent", "maxsun-rgb-release-builder")
    req.add_header("X-GitHub-Api-Version", "2022-11-28")
    if body is not None:
        req.add_header("Content-Type", ctype)
    try:
        with urllib.request.urlopen(req, timeout=120) as resp:
            return resp.status, resp.read(), dict(resp.headers)
    except urllib.error.HTTPError as exc:
        return exc.code, exc.read(), dict(exc.headers)


def need(st: int, body: bytes, what: str, allowed=(200, 201)) -> bytes:
    if st not in allowed:
        text = body.decode("utf-8", "replace")
        # GitHub errors contain no token; still report only a bounded text.
        raise RuntimeError(f"{what}: HTTP {st}: {text[:700]}")
    return body


def git_blob_sha(data: bytes) -> str:
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()


def desired_files() -> list[Path]:
    paths = [ROOT / n for n in (".gitignore", "LICENSE", "README.md", "admin.manifest", "build.cmd")]
    for folder, suffix in (("assets", None), ("docs", None), ("src", ".cs"), ("tests", None), ("tools", ".py")):
        for path in sorted((ROOT / folder).iterdir()):
            if not path.is_file() or "__pycache__" in path.parts:
                continue
            if suffix is None or path.suffix == suffix:
                paths.append(path)
    return paths


def main() -> int:
    if ARCHIVE.resolve().parent != (ROOT / "dist").resolve() or not ARCHIVE.is_file():
        raise RuntimeError("release zip missing or wrong path")
    if not NOTES.is_file() or not TOKEN:
        raise RuntimeError("release notes or token missing")
    print("repo", f"{OWNER}/{REPO}", "target", TAG)
    st, body, _ = call("GET", API)
    repo = json.loads(need(st, body, "GET repo"))
    print("repo permissions push=", repo.get("permissions", {}).get("push"), "default_branch=", repo.get("default_branch"))
    if repo.get("default_branch") != "main" or not repo.get("permissions", {}).get("push"):
        raise RuntimeError("repository is not writable main/default branch or token lacks push")
    st, body, _ = call("GET", f"{API}/git/ref/heads/main")
    head = json.loads(need(st, body, "GET main"))["object"]["sha"]
    print("remote previous head", head)
    state = json.loads(STATE.read_text("utf-8")) if STATE.is_file() else {}
    target_commit = state.get("commit")
    if head != EXPECTED_HEAD and head != target_commit:
        raise RuntimeError("remote main moved since inspected; refusing to overwrite unknown work")
    if head == EXPECTED_HEAD:
        st, body, _ = call("GET", f"{API}/git/commits/{head}")
        commit_obj = json.loads(need(st, body, "GET previous commit"))
        base_tree = commit_obj["tree"]["sha"]
        st, body, _ = call("GET", f"{API}/git/trees/{base_tree}?recursive=1")
        old_tree = json.loads(need(st, body, "GET previous tree"))
        if old_tree.get("truncated"):
            raise RuntimeError("remote tree unexpectedly truncated")
        remote_blobs = {e["path"]: e["sha"] for e in old_tree["tree"] if e["type"] == "blob"}
        paths = desired_files()
        entries = []
        uploaded = 0
        reused = 0
        for path in paths:
            rel = path.relative_to(ROOT).as_posix()
            data = path.read_bytes()
            local_sha = git_blob_sha(data)
            if remote_blobs.get(rel) == local_sha:
                blob_sha = local_sha
                reused += 1
            else:
                st, body, _ = call("POST", f"{API}/git/blobs", {"content": base64.b64encode(data).decode("ascii"), "encoding": "base64"})
                blob_sha = json.loads(need(st, body, "POST blob " + rel))["sha"]
                if blob_sha != local_sha:
                    raise RuntimeError(f"blob roundtrip mismatch: {rel} local={local_sha} remote={blob_sha}")
                uploaded += 1
                print("blob", rel, len(data), blob_sha[:10])
            entries.append({"path": rel, "mode": "100644", "type": "blob", "sha": blob_sha})
        removed = sorted(set(remote_blobs) - {e["path"] for e in entries})
        print("files", len(entries), "uploaded", uploaded, "unchanged", reused, "removed", removed)
        st, body, _ = call("POST", f"{API}/git/trees", {"tree": entries})
        new_tree = json.loads(need(st, body, "POST full tree"))["sha"]
        message = (
            "v1.1.1: 降低后台灯效分配并提高界面可读性\n\n"
            "- 渲染器/控制器复用帧与待写块缓冲，清除热路径临时对象和诊断字符串分配\n"
            "- 新增逐字节等价、渲染零分配与控制器刷新零分配回归，共13组通过\n"
            "- 放大并按角色缓存字体，改进日志/提示可读性；协议、输出字节、配置格式不变\n"
            "- 更新版本、文档、125% DPI 实机预览与发布包；真实灯带仍由用户本地验收\n"
        )
        st, body, _ = call("POST", f"{API}/git/commits", {"message": message, "tree": new_tree, "parents": [head]})
        target_commit = json.loads(need(st, body, "POST commit"))["sha"]
        print("new commit", target_commit)
        st, body, _ = call("PATCH", f"{API}/git/refs/heads/main", {"sha": target_commit, "force": False})
        ref = json.loads(need(st, body, "PATCH main"))
        if ref["object"]["sha"] != target_commit:
            raise RuntimeError("main ref did not advance to new commit")
        STATE.parent.mkdir(exist_ok=True)
        STATE.write_text(json.dumps({"commit": target_commit, "tree": new_tree}, indent=2), "utf-8")
        print("PATCH main ->", target_commit)
    else:
        print("resuming previously published commit", target_commit)

    st, body, _ = call("GET", f"{API}/git/ref/heads/main")
    if json.loads(need(st, body, "GET main after commit"))["object"]["sha"] != target_commit:
        raise RuntimeError("main readback differs from published commit")
    # Verify key bytes in the remote commit, not just the local working copy.
    for rel in (
        "README.md",
        "src/FrameEncoder.cs",
        "src/LedController.cs",
        "tests/VerificationAllocation.cs",
        "docs/VERIFICATION.md",
        "docs/release-notes-v1.1.1.md",
        "docs/screenshot-main.png",
        "tools/package_release.py",
    ):
        st, body, _ = call("GET", f"{API}/contents/{rel}?ref={target_commit}")
        remote_data = base64.b64decode(json.loads(need(st, body, "GET remote " + rel))["content"])
        if hashlib.sha256(remote_data).hexdigest() != hashlib.sha256((ROOT / rel).read_bytes()).hexdigest():
            raise RuntimeError("published file readback differs: " + rel)
        print("verified remote bytes", rel, len(remote_data))

    st, body, _ = call("GET", f"{API}/releases/tags/{TAG}")
    if st == 404:
        release_payload = {
            "tag_name": TAG,
            "target_commitish": target_commit,
            "name": f"MaxsunRgb v{VERSION} · 更轻的后台灯效与更清晰的界面",
            "body": NOTES.read_text("utf-8"),
            "draft": False,
            "prerelease": False,
        }
        st, body, _ = call("POST", f"{API}/releases", release_payload)
        release = json.loads(need(st, body, "POST release"))
        print("release created", release["html_url"])
    else:
        release = json.loads(need(st, body, "GET release"))
        if release.get("draft"):
            raise RuntimeError("existing release is draft; inspect before changing")
        print("release already exists", release["html_url"])
    if release["tag_name"] != TAG:
        raise RuntimeError("release tag mismatch")

    archive_bytes = ARCHIVE.read_bytes()
    archive_sha = hashlib.sha256(archive_bytes).hexdigest()
    st, body, _ = call("GET", f"{API}/releases/{release['id']}/assets")
    assets = json.loads(need(st, body, "GET release assets"))
    existing = next((a for a in assets if a["name"] == PACKAGE), None)
    if existing is None:
        upload = release["upload_url"].split("{")[0] + f"?name={PACKAGE}"
        st, body, _ = call("POST", upload, raw=archive_bytes, ctype="application/zip")
        asset = json.loads(need(st, body, "upload release asset"))
        print("asset uploaded", asset["name"], asset["size"], asset["browser_download_url"])
    else:
        asset = existing
        print("asset already exists", asset["name"], asset["size"])
    if asset["size"] != len(archive_bytes):
        raise RuntimeError("uploaded asset size mismatch")
    st, body, _ = call("GET", asset["browser_download_url"])
    downloaded = need(st, body, "download published asset")
    if hashlib.sha256(downloaded).hexdigest() != archive_sha:
        raise RuntimeError("downloaded release asset SHA-256 mismatch")
    print("release url", release["html_url"])
    print("asset url", asset["browser_download_url"])
    print("downloaded bytes", len(downloaded), "sha256", archive_sha.upper())
    st, body, _ = call("GET", f"{API}/git/ref/tags/{TAG}")
    tag = json.loads(need(st, body, "GET tag"))
    print("tag object", tag["object"]["sha"], "type", tag["object"]["type"])
    if tag["object"]["sha"] != target_commit:
        raise RuntimeError("remote tag does not point to published commit")
    print("PUBLISH VERIFIED")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("PUBLISH FAILED:", str(exc), file=sys.stderr)
        sys.exit(1)
