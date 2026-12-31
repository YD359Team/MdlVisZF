"""Select only verified CI archives for the tag or an equivalent merged candidate."""
import json
import os
import re
import subprocess
from pathlib import Path


def git(*args):
    return subprocess.check_output(["git", *args], text=True).strip()


def mac_job(commit):
    # The 0.2.0 merge changed the runner and release orchestration in ci.yml.
    # Allow only the known runner difference within the build job.
    ci = git("show", commit + ":.github/workflows/ci.yml")
    job = re.search(r"^  mac:\n.*?(?=^  [\w-]+:|\Z)", ci, re.M | re.S)
    if not job:
        return None
    return re.sub(r"^    runs-on: macos-(15|26)$", "    runs-on: macos", job[0], flags=re.M).strip()


def candidates(commit):
    yield commit
    parents = git("show", "-s", "--format=%P", commit).split()
    if len(parents) != 2:
        return
    source = parents[1]
    changed = git("diff", "--name-only", "--no-renames", source, commit)
    if not changed or (changed == ".github/workflows/ci.yml" and mac_job(commit)
                       and mac_job(commit) == mac_job(source)):
        yield source


def api(resource):
    return json.loads(subprocess.check_output(
        ["gh", "api", "repos/" + os.environ["GITHUB_REPOSITORY"] + "/" + resource]))


def eligible_preview(run, source):
    # Never promote a PR merge ref or a ZIP from an unrelated workflow.
    if (run["head_sha"] != source or run["conclusion"] != "success"
            or (run.get("head_repository") or {}).get("full_name") != os.environ["GITHUB_REPOSITORY"]):
        return False
    if run.get("path") == ".github/workflows/mac-preview.yml":
        return run["event"] in ("push", "workflow_dispatch")
    return run.get("path") == ".github/workflows/ci.yml" and run["event"] == "push"


def find_run(commit):
    for source in candidates(commit):
        runs = api("actions/runs?status=success&per_page=100&head_sha=" + source)
        for run in runs["workflow_runs"]:
            if not eligible_preview(run, source):
                continue
            artifacts = api(f"actions/runs/{run['id']}/artifacts")["artifacts"]
            if any(a["name"] == "MdlVisZF-mac-universal" and not a["expired"] for a in artifacts):
                print(f"Reusable macOS archive from {source}, run {run['id']}")
                return run["id"]
    return ""


def main():
    tag = os.environ["TAG"]
    if not re.fullmatch(r"v\d+\.\d+\.\d+", tag):
        raise ValueError("Expected a stable version tag such as v0.2.0")
    commit = git("rev-parse", "--verify", "refs/tags/" + tag + "^{commit}")
    if os.environ.get("EXPECTED") and os.environ["EXPECTED"] != commit:
        raise ValueError("Release commit does not match the tag")
    if f"<Version>{tag[1:]}</Version>" not in git("show", commit + ":Directory.Build.props"):
        raise ValueError("Tag and project version differ")
    release = api("releases/tags/" + tag)
    if release["draft"] or release["tag_name"] != tag:
        raise ValueError("Expected an existing published release")
    file = f"MdlVisZF-{tag[1:]}-mac-universal.zip"
    existing = any(a["name"] == file and a["state"] == "uploaded" for a in release["assets"])
    run = ""
    if not existing and os.environ.get("REBUILD") != "true":
        try:
            run = find_run(commit)
        except subprocess.CalledProcessError:
            print("::warning::Could not query previous archives. Building from the tag.")
    with Path(os.environ["GITHUB_OUTPUT"]).open("a") as output:
        print(f"tag={tag}\ncommit={commit}\nrun={run}\nexisting={str(existing).lower()}", file=output)


if __name__ == "__main__":
    main()
