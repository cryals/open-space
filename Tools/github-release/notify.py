"""Announce a successfully published build using the Open-Space changelog webhook."""

import json
import os
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen


def payload(version, timestamp):
    return {
        "flags": 36864,
        "allowed_mentions": {"parse": ["everyone", "roles"]},
        "components": [{
            "type": 17,
            "components": [
                {"type": 10, "content": "### <:packageF:1584622073370771720> Сборка опубликована\nНовая сборка опубликована и доступна для обновления сервера."},
                {"type": 14, "spacing": 1, "divider": True},
                {"type": 10, "content": f"-# <t:{timestamp}:d> • Version: {version[:12]}"},
            ],
        }],
        "username": "Publish",
    }


if __name__ == "__main__":
    webhook = os.environ.get("OS_CHANGELOG_DISCORD_WEBHOOK", "")
    if not webhook:
        raise SystemExit("OS_CHANGELOG_DISCORD_WEBHOOK is required")
    request = Request(
        webhook + ("&" if "?" in webhook else "?") + "wait=true&with_components=true",
        data=json.dumps(payload(os.environ["GITHUB_SHA"], int(time.time()))).encode(),
        headers={"Content-Type": "application/json", "User-Agent": "Open-Space-Publish"},
        method="POST",
    )
    try:
        with urlopen(request, timeout=30) as response:
            if response.status != 200:
                raise SystemExit(f"Discord returned HTTP {response.status}")
    except HTTPError as error:
        raise SystemExit(f"Discord returned HTTP {error.code}") from None
    except URLError:
        raise SystemExit("Discord notification could not be delivered") from None
