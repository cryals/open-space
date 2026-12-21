"""Prepare the ZIP download advertised by /info and the Watchdog update manifest."""

import argparse
import hashlib
import json
import os
from datetime import datetime, timezone
from pathlib import Path
from zipfile import ZipFile


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def prepare(directory, repository, version, engine_version):
    client = directory / "SS14.Client.zip"
    base = f"https://github.com/{repository}/releases/download/build-{version}"
    client_download = {"url": f"{base}/{client.name}", "sha256": sha256(client)}
    build = {
        "fork_id": "open-space",
        "version": version,
        "engine_version": engine_version,
        "download": client_download["url"],
        "hash": client_download["sha256"],
    }
    servers = {}
    for rid in ("linux-x64", "win-x64"):
        server = directory / f"SS14.Server_{rid}.zip"
        with ZipFile(server) as archive:
            if not archive.namelist():
                raise ValueError("Empty server package")
        with ZipFile(server, "a") as archive:
            if "build.json" in archive.namelist():
                if json.loads(archive.read("build.json")) != build:
                    raise ValueError("Server package already describes a different client build")
            else:
                archive.writestr("build.json", json.dumps(build))
        servers[rid] = {"url": f"{base}/{server.name}", "sha256": sha256(server)}

    manifest = {"builds": {version: {
        "time": datetime.now(timezone.utc).isoformat(),
        "client": client_download,
        "server": servers,
    }}}
    (directory / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--engine-version", required=True)
    args = parser.parse_args()
    prepare(Path("release"), os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"], args.engine_version)
