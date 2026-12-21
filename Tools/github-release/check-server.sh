#!/usr/bin/env bash
# Check the build advertised to launchers by the packaged server.
set -euo pipefail

release_dir="$PWD/release"
instance=$(mktemp -d)
unzip -q "$release_dir/SS14.Server_linux-x64.zip" -d "$instance"
cd "$instance"
dotnet Robust.Server.dll --cvar net.bindto=127.0.0.1 --cvar net.port=21212 \
  --cvar status.bind=127.0.0.1:21212 --cvar status.enabled=true --cvar hub.advertise=false >server.log 2>&1 &
server_pid=$!
trap 'kill "$server_pid" 2>/dev/null || true' EXIT

for ((attempt=0; attempt<90; attempt++)); do
  if curl --silent --fail --max-time 2 http://127.0.0.1:21212/info -o info.json; then
    jq -e --arg version "$GITHUB_SHA" --slurpfile manifest "$release_dir/manifest.json" \
      --slurpfile package build.json '
        .build as $build | $manifest[0].builds[$version].client as $client |
        $build.version == $version and $build.fork_id == "open-space" and
        $build.engine_version == $package[0].engine_version and
        $build.acz == false and $build.download_url == $client.url and $build.hash == $client.sha256
      ' info.json
    exit 0
  fi
  kill -0 "$server_pid" 2>/dev/null || break
  sleep 2
done

tail -80 server.log
exit 1
