import { readFile } from "node:fs/promises";
import { setTimeout as delay } from "node:timers/promises";
import yaml from "js-yaml";
import { findBotComment, githubRequest, requireSuccess } from "./github-api.mjs";
import { claCheckbox, readDescription } from "./pr-description.mjs";

const changelogPath = "Resources/Changelog/OpenSpaceChangelog.yml";
const deliveryMarker = "<!-- os-changelog:discord:";
const mediaLink = /<img\b[^>]*?\s+src\s*=\s*["'](?<html>https?:\/\/[^"'<>\s]+)["'][^>]*>|!\[[^\]\n]*\]\(<?(?<markdown>https?:\/\/[^)<>\s]+)>?[^\n)]*\)|(?<link>https?:\/\/[^<>"'\s)\]]+)/gi;
const imageExtension = /\.(avif|gif|jpe?g|png|webp)$/i;
const categories = {
    Add: "<:newbuttonF:1584131827940065280> Добавлено",
    Fix: "<:bugF:1584131791005024296> Исправлено",
    Tweak: "<:hammerandpickF:1584131746553659442> Изменено",
    Remove: "<:wastebasketF:1584135920695640125> Удалено",
};

export function getImages(media) {
    const images = new Set();
    for (const { groups } of media.matchAll(mediaLink)) {
        const source = groups.html ?? groups.markdown ?? groups.link.replace(/[.,;]+$/, "");
        const url = URL.parse(source.replaceAll("&amp;", "&"));
        if (!url || url.username || url.password)
            continue;
        if (!imageExtension.test(url.pathname) && (groups.link || /\.(mp4|mov|webm)$/i.test(url.pathname)))
            continue;
        if (url.hostname === "github.com" && /^\/[^/]+\/[^/]+\/blob\//.test(url.pathname)) {
            url.hostname = "raw.githubusercontent.com";
            url.pathname = url.pathname.replace("/blob/", "/");
        }
        images.add(url.href);
        if (images.size === 10)
            break;
    }
    return [...images];
}

export function discordPayload(pr, { author, entries, media }) {
    const escape = (text) => text.replace(/[\\`*_~|\[\]<>]/g, "\\$&");
    const header = [
        "<:bustinsilhouetteF:1584131858851963012> " + escape(author),
        "### Ченджлог • [PR #" + pr.number + "](<" + pr.html_url + ">)",
        escape(pr.title),
    ].join("\n");
    const timestamp = Math.floor(Date.parse(pr.merged_at) / 1000);
    const footer = "-# <:oneoclockF:1584131692350939196> <t:" + timestamp + ":d> • ID: " + pr.number;
    const groups = [];
    for (const [type, heading] of Object.entries(categories)) {
        const bullets = entries.filter((entry) => entry.type === type).map(({ message }) => "• " + message);
        if (bullets.length)
            groups.push([heading, ...bullets].join("\n"));
    }
    const changes = groups.join("\n\n");
    if (header.length + changes.length + footer.length > 4000)
        throw new Error("Сократите ченджлог. Discord принимает до 4000 символов в текстовых блоках сообщения.");

    const divider = { type: 14, spacing: 1, divider: true };
    const components = [{ type: 10, content: header }, divider, { type: 10, content: changes }];
    const images = getImages(media);
    if (images.length)
        components.push({ type: 12, items: images.map((url) => ({ media: { url } })) });
    components.push(divider, { type: 10, content: footer });
    return {
        flags: 36864,
        allowed_mentions: { parse: [] },
        components: [{ type: 17, components }],
        username: "Changelog",
    };
}

export function appendEntry(source, pr, { author, entries }) {
    const changelog = yaml.load(source, { schema: yaml.CORE_SCHEMA });
    const existing = changelog.Entries.find((entry) => entry.url === pr.html_url);
    if (existing) {
        if (existing.author === author && existing.changes.length === entries.length &&
            entries.every(({ type, message }, i) => type === existing.changes[i].type && message === existing.changes[i].message))
            return null;
        existing.author = author;
        existing.changes = entries;
        return yaml.dump(changelog, { noArrayIndent: true, lineWidth: -1 });
    }
    const lastId = changelog.Entries.reduce((max, entry) => Math.max(max, entry.id), 0);
    changelog.Entries.push({
        author,
        changes: entries,
        id: lastId + 1,
        time: pr.merged_at,
        url: pr.html_url,
    });
    return yaml.dump(changelog, { noArrayIndent: true, lineWidth: -1 });
}

export async function updateGameChangelog(pr, description, env) {
    const request = githubRequest(env, env.OS_CHANGELOG_GITHUB_TOKEN || env.GH_TOKEN);

    if (await writeGameEntry(request, pr.base.ref, pr, description))
        return;

    console.log("Прямая запись в " + pr.base.ref + " запрещена. Открываю PR с ченджлогом.");
    await openChangelogPr(request, env.GITHUB_REPOSITORY.split("/")[0], pr, description);
}

async function writeGameEntry(request, branch, pr, description) {
    const file = "/contents/" + changelogPath;
    // Re-read the file after a concurrent update so both PRs keep their entries.
    for (let attempt = 0; attempt < 5; attempt++) {
        const response = await request(file + "?ref=" + encodeURIComponent(branch));
        if (!response.ok)
            throw new Error("Не удалось прочитать " + changelogPath + " в ветке " + branch + " (HTTP " + response.status + ").");
        const { content, sha } = await response.json();
        const updated = appendEntry(Buffer.from(content, "base64").toString("utf8"), pr, description);
        if (updated === null) {
            console.log("PR #" + pr.number + " уже записан в ченджлог в ветке " + branch + ".");
            return true;
        }
        const result = await request(file, "PUT", {
            message: "os-changelog: PR #" + pr.number,
            branch,
            content: Buffer.from(updated).toString("base64"),
            sha,
        });
        if (result.ok) {
            console.log("Запись для PR #" + pr.number + " добавлена в ветку " + branch + ".");
            return true;
        }
        if ([403, 409, 422].includes(result.status)) {
            const reason = await result.text();
            const rateLimited = result.headers.get("x-ratelimit-remaining") === "0" ||
                result.headers.has("retry-after") || /rate limit/i.test(reason);
            if (!rateLimited && (result.status === 403 ||
                /GH006|GH013|protected branch|repository rule violations|changes must be made through a pull request/i.test(reason)))
                return false;
        }
        if (result.status !== 409)
            throw new Error("GitHub отклонил обновление ченджлога в " + branch + " (HTTP " + result.status + ").");
        await delay((attempt + 1) * 500 + Math.random() * 500);
    }
    throw new Error("Не удалось обновить игровой ченджлог из-за одновременных записей. Перезапустите задачу.");
}

async function openChangelogPr(request, owner, pr, description) {
    const base = pr.base.ref;
    const head = "os-changelog-pr-" + pr.number;
    const query = new URLSearchParams({ state: "open", base, head: owner + ":" + head });
    const existing = await request("/pulls?" + query);
    if (!existing.ok)
        throw new Error("Не удалось проверить существующие PR с ченджлогом (HTTP " + existing.status + ").");
    const [existingPr] = await existing.json();

    const headRef = "/git/ref/heads/" + head;
    const branch = await request(headRef);
    if (branch.status === 404) {
        const baseRef = await request("/git/ref/heads/" + base.split("/").map(encodeURIComponent).join("/"));
        if (!baseRef.ok)
            throw new Error("Не удалось получить ссылку на ветку " + base + " (HTTP " + baseRef.status + ").");
        const { object: { sha } } = await baseRef.json();
        const created = await request("/git/refs", "POST", { ref: "refs/heads/" + head, sha });
        if (!created.ok)
            throw new Error("Не удалось создать ветку " + head + " (HTTP " + created.status + ").");
    } else if (!branch.ok) {
        throw new Error("Не удалось проверить ветку " + head + " (HTTP " + branch.status + ").");
    }

    if (!await writeGameEntry(request, head, pr, description))
        throw new Error("GitHub запретил запись в резервную ветку " + head + ".");

    if (existingPr) {
        console.log("Запись проверена в резервном PR и ожидает слияния. " + existingPr.html_url);
        return;
    }

    const created = await request("/pulls", "POST", {
        base,
        head,
        title: "[Tweak] Update Open Space changelog for PR #" + pr.number,
        body: [
            "# Описание PR",
            "Добавляет в игровой ченджлог запись из PR #" + pr.number + ".",
            "GitHub запретил прямую запись в целевую ветку.",
            "",
            "## Тип PR",
            "- [x] Tweak",
            "",
            "## Лицензионное соглашение",
            "- [ ] " + claCheckbox,
        ].join("\n"),
    });
    if (created.status === 403)
        throw new Error("GitHub запретил открывать PR. Проверьте право Pull requests: write и настройку Allow GitHub Actions to create and approve pull requests.");
    if (!created.ok)
        throw new Error("Не удалось открыть PR с ченджлогом (HTTP " + created.status + ").");
    const { html_url } = await created.json();
    console.log("Открыт PR с ченджлогом. " + html_url);
}

async function postDiscord(request, number, previous, webhook, payload) {
    const url = URL.parse(webhook ?? "");
    if (url?.origin !== "https://discord.com" || !/^\/api\/(?:v\d+\/)?webhooks\/\d+\/[\w.-]+$/.test(url.pathname))
        throw new Error("Укажите URL вебхука Discord в секрете OS_CHANGELOG_DISCORD_WEBHOOK.");
    url.searchParams.set("with_components", "true");
    url.searchParams.set("wait", "true");
    const save = async (comment, state, text) => {
        const path = comment ? "/issues/comments/" + comment.id : "/issues/" + number + "/comments";
        const body = deliveryMarker + state + " -->\n" + text;
        return requireSuccess(await request(path, comment ? "PATCH" : "POST", { body }), "Не удалось сохранить статус доставки Discord");
    };
    const delivery = await save(previous, "pending",
        "Отправка ченджлога в Discord начата. Если запуск прервался, проверьте канал по номеру PR перед повторной отправкой.");
    const result = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload),
        redirect: "error",
        signal: AbortSignal.timeout(30_000),
    }).catch(() => {
        throw new Error("Не удалось получить подтверждение публикации от Discord.");
    });
    if (!result.ok) {
        if (result.status >= 400 && result.status < 500 && result.status !== 408)
            await save(delivery, "retry", "Discord отклонил публикацию. Запуск можно повторить.");
        throw new Error("Discord отклонил публикацию (HTTP " + result.status + ").");
    }
    const { id } = await result.json();
    if (typeof id !== "string" || !/^\d+$/.test(id))
        throw new Error("Discord не вернул идентификатор сообщения.");
    await save(delivery, "sent:" + id, "Ченджлог опубликован в Discord. ID сообщения: " + id + ".");
    console.log("Discord подтвердил публикацию.");
}

export async function publishChangelog(number, env) {
    const request = githubRequest(env);
    const pr = await requireSuccess(await request("/pulls/" + number), "Не удалось получить актуальные данные PR");
    if (!pr?.merged)
        return;
    const description = readDescription(pr.body, pr.user.login);
    if (!description.entries.length) {
        console.log("В PR #" + pr.number + " нет записей в блоке :cl:.");
        return;
    }
    if (description.typeWarning) {
        console.log("Ченджлог пропущен. " + description.typeWarning);
        return;
    }
    const delivery = await findBotComment(request, number, deliveryMarker);
    if (delivery?.body.startsWith(deliveryMarker + "sent:")) {
        console.log("Ченджлог уже опубликован в Discord. " + delivery.html_url);
        return;
    }
    if (delivery && !delivery.body.startsWith(deliveryMarker + "retry -->"))
        throw new Error("Результат предыдущей отправки в Discord неизвестен. Сверьте публикацию с записью доставки в PR #" + number + ".");

    const payload = discordPayload(pr, description);
    await updateGameChangelog(pr, description, env);
    await postDiscord(request, number, delivery, env.OS_CHANGELOG_DISCORD_WEBHOOK, payload);
}

if (import.meta.main) {
    const { number } = JSON.parse(await readFile(process.env.GITHUB_EVENT_PATH, "utf8"));
    await publishChangelog(number, process.env);
}
