import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import yaml from "js-yaml";
import { appendEntry, discordPayload, getImages, publishChangelog, updateGameChangelog } from "./changelog.mjs";
import { check, feedback } from "./check-pr.mjs";
import { readDescription } from "./pr-description.mjs";

const template = await readFile(new URL("../../.github/PULL_REQUEST_TEMPLATE.md", import.meta.url), "utf8");
const gameFile = await readFile(new URL("../../Resources/Changelog/OpenSpaceChangelog.yml", import.meta.url), "utf8");
const seed = yaml.dump({ ...yaml.load(gameFile, { schema: yaml.CORE_SCHEMA }), Entries: [] });
const pr = {
    number: 42,
    title: "[Fix] Обновить интерфейс",
    html_url: "https://github.com/owner/repo/pull/42",
    merged_at: "2026-12-20T10:00:00Z",
};

function description(source) {
    return readDescription(source, "pr-author");
}

test("the blank PR template has no changelog, selected type or accepted CLA", () => {
    const result = description(template);
    assert.deepEqual(result.entries, []);
    assert.match(result.typeWarning, /Отметьте один пункт/);
    assert.match(feedback(result), /нет подтверждения CLA/);
    assert.equal(result.acceptsCla, false);
});

test("one changelog type can coexist with a Port checkbox and verified credits", () => {
    const result = description(template.replace("[ ] Fix", "[X] Fix").replace("[ ] Port", "[x] Port")
        .replace("[ ] Я прочитал", "[x] Я прочитал") + "\n:cl: upstream-author\n- add: Новое\n- remove: Старое\n- fix: Ошибка\n- tweak: Настройка");
    assert.equal(result.typeWarning, "");
    assert.equal(result.acceptsCla, true);
    assert.equal(result.author, "upstream-author");
    assert.deepEqual(result.entries.map(({ type }) => type), ["Add", "Remove", "Fix", "Tweak"]);
});

test("multiple types produce a different message and checked examples in code are ignored", () => {
    const result = description(template.replace("[ ] Fix", "[x] Fix").replace("[ ] Feature", "[x] Feature")
        .replace("## Лицензионное соглашение", "## Лицензионное соглашение\n~~~\n" +
            template.match(/- \[ \] Я прочитал.*/)[0].replace("[ ]", "[x]") + "\n~~~"));
    assert.equal(result.acceptsCla, false);
    assert.match(feedback(result), /выбрано несколько пунктов.*Оставьте одну отметку/);
    assert.match(feedback(result), /До этого PR нельзя влить/);
});

test("the media gallery keeps the first ten unique images and ignores video links", () => {
    const result = description(`## Медиа
https://example.com/clip.mp4
![Картинка](https://github.com/user-attachments/assets/abcd)
<img src="https://github.com/owner/repo/blob/main/screen.png">
https://raw.githubusercontent.com/owner/repo/main/screen.png
${Array.from({ length: 10 }, (_, index) => "https://example.com/" + index + ".gif").join("\n")}
## Проверка
https://example.com/outside.png`);
    const images = getImages(result.media);
    assert.equal(images.length, 10);
    assert.deepEqual(images.slice(0, 3), [
        "https://github.com/user-attachments/assets/abcd",
        "https://raw.githubusercontent.com/owner/repo/main/screen.png",
        "https://example.com/0.gif",
    ]);
    assert.equal(images.at(-1), "https://example.com/7.gif");
});

test("Discord groups entries by their own prefixes and omits an empty gallery", () => {
    const parsed = description("## Тип PR\n- [x] Feature\n:cl:\n- add: Окно\n- fix: Кнопка\n- tweak: Цвет\n- remove: Старая панель");
    const payload = discordPayload(pr, parsed);
    const { components } = payload.components[0];
    assert.equal(payload.flags, 36864);
    assert.deepEqual(payload.allowed_mentions, { parse: [] });
    assert.deepEqual(components.map(({ type }) => type), [10, 14, 10, 14, 10]);
    assert.match(components[0].content, /pr-author.*\n.*PR #42.*\n.*Обновить интерфейс/);
    assert.match(components[2].content, /Добавлено\n• Окно\n\n.*Исправлено\n• Кнопка\n\n.*Изменено\n• Цвет/);
    assert.match(components[2].content, /<:wastebasketF:1584135920695640125> Удалено\n• Старая панель/);
    assert.match(components.at(-1).content, /<t:\d+:d> • ID: 42$/);
});

test("the game YAML preserves all entry types and skips a PR already recorded", () => {
    const parsed = description(":cl:\n- remove: Старое окно\n- add: Кнопка: «Вход»");
    const written = appendEntry(seed, pr, parsed);
    const changelog = yaml.load(written, { schema: yaml.CORE_SCHEMA });
    assert.deepEqual(changelog.Entries.at(-1), {
        author: "pr-author",
        changes: parsed.entries,
        id: 1,
        time: pr.merged_at,
        url: pr.html_url,
    });
    assert.equal(appendEntry(written, pr, parsed), null);
});

const env = {
    GITHUB_API_URL: "https://api.github.com",
    GITHUB_SERVER_URL: "https://github.com",
    GITHUB_REPOSITORY: "owner/repo",
    GITHUB_RUN_ID: "92",
    GH_TOKEN: "mock-token",
};

test("a merged PR with an empty changelog stays silent even when it has media", async (t) => {
    const fetch = t.mock.method(globalThis, "fetch", () => assert.fail("Unexpected network request"));
    await publishChangelog({
        ...pr,
        merged: true,
        user: { login: "pr-author" },
        body: "## Медиа\nhttps://example.com/image.png\n## Тип PR\n- [x] Feature\n:cl:\n<!-- - add: hidden -->",
    }, "discord", env);
    assert.equal(fetch.mock.callCount(), 0);
});

test("the game CI preserves a concurrent PR entry when the first update conflicts", async (t) => {
    const parsed = description(":cl:\n- fix: Интерфейс");
    const firstPr = { ...pr, number: 41, html_url: "https://github.com/owner/repo/pull/41" };
    const concurrent = appendEntry(seed, firstPr, parsed);
    let reads = 0;
    let writes = 0;
    t.mock.method(globalThis, "fetch", async (url, options) => {
        assert.equal(url.pathname, "/repos/owner/repo/contents/Resources/Changelog/OpenSpaceChangelog.yml");
        if (options.method !== "PUT") {
            assert.equal(url.searchParams.get("ref"), "master");
            const content = Buffer.from(reads++ ? concurrent : seed).toString("base64");
            return Response.json({ content, sha: "sha-" + reads });
        }
        const body = JSON.parse(options.body);
        assert.equal(body.sha, "sha-" + reads);
        if (++writes === 1)
            return Response.json({}, { status: 409 });
        const data = yaml.load(Buffer.from(body.content, "base64").toString("utf8"));
        assert.deepEqual(data.Entries.map(({ id, url }) => [id, url]), [[1, firstPr.html_url], [2, pr.html_url]]);
        return Response.json({});
    });
    await updateGameChangelog({ ...pr, base: { ref: "master" } }, parsed, env);
    assert.equal(writes, 2);
});

test("a protected branch gets one fallback PR, with the original changelog entry", async (t) => {
    const parsed = description(":cl:\n- remove: Старая панель");
    const sourcePr = { ...pr, base: { ref: "master" } };
    const head = "os-changelog-pr-42";
    let openPr;
    let committed = false;
    t.mock.method(globalThis, "fetch", async (url, { method, body: requestBody }) => {
        const path = url.pathname.replace("/repos/owner/repo", "");
        const body = requestBody ? JSON.parse(requestBody) : undefined;
        if (path === "/contents/Resources/Changelog/OpenSpaceChangelog.yml") {
            if (method === "GET")
                return Response.json({ content: Buffer.from(seed).toString("base64"), sha: "file-sha" });
            if (body.branch === "master")
                return Response.json({ message: "GH013: Changes must be made through a pull request." }, { status: 409 });
            assert.equal(body.branch, head);
            assert.equal(body.sha, "file-sha");
            const data = yaml.load(Buffer.from(body.content, "base64").toString("utf8"));
            assert.equal(data.Entries[0].url, pr.html_url);
            assert.deepEqual(data.Entries[0].changes, parsed.entries);
            committed = true;
            return Response.json({});
        }
        if (path === "/git/ref/heads/" + head)
            return Response.json({}, { status: 404 });
        if (path === "/git/ref/heads/master")
            return Response.json({ object: { sha: "base-sha" } });
        if (path === "/git/refs") {
            assert.deepEqual(body, { ref: "refs/heads/" + head, sha: "base-sha" });
            return Response.json({}, { status: 201 });
        }
        assert.equal(path, "/pulls");
        if (method === "GET") {
            assert.equal(url.searchParams.get("head"), "owner:" + head);
            return Response.json(openPr ? [openPr] : []);
        }
        assert.equal(openPr, undefined);
        assert.equal(committed, true);
        assert.equal(body.base, "master");
        assert.equal(body.head, head);
        assert.equal(readDescription(body.body, "bot").acceptsCla, false);
        openPr = { html_url: "https://github.com/owner/repo/pull/43" };
        return Response.json(openPr, { status: 201 });
    });
    await updateGameChangelog(sourcePr, parsed, env);
    assert.ok(openPr);
    await updateGameChangelog(sourcePr, parsed, env);
});

test("the PR CI blocks missing CLA, then clears the status and edits the existing bot comment", async (t) => {
    const selectedTypes = template.replace("[ ] Fix", "[x] Fix").replace("[ ] Tweak", "[x] Tweak");
    let body = selectedTypes;
    let botComment;
    const statuses = [];
    t.mock.method(globalThis, "fetch", async (url, { method, body: requestBody }) => {
        if (url.endsWith("/pulls/42"))
            return Response.json({ state: "open", body, user: { login: "pr-author" }, head: { sha: "pr-head" } });
        if (url.endsWith("/statuses/pr-head")) {
            assert.equal(method, "POST");
            const status = JSON.parse(requestBody);
            assert.equal(status.context, "os-pr-check / CLA");
            statuses.push(status.state);
            return Response.json({});
        }
        if (method === "GET")
            return Response.json(botComment ? [botComment] : []);
        if (botComment)
            assert.equal(method + " " + new URL(url).pathname, "PATCH /repos/owner/repo/issues/comments/15");
        else
            assert.equal(method + " " + new URL(url).pathname, "POST /repos/owner/repo/issues/42/comments");
        botComment = { id: 15, user: { login: "github-actions[bot]" }, body: JSON.parse(requestBody).body };
        return Response.json(botComment);
    });
    assert.equal(await check(pr.number, env), false);
    assert.match(botComment.body, /выбрано несколько пунктов[^]*нет подтверждения CLA/);
    body = selectedTypes.replace("[ ] Я прочитал", "[x] Я прочитал");
    assert.equal(await check(pr.number, env), true);
    assert.match(botComment.body, /выбрано несколько пунктов/);
    assert.doesNotMatch(botComment.body, /нет подтверждения CLA/);
    body = body.replace("[x] Tweak", "[ ] Tweak");
    assert.equal(await check(pr.number, env), true);
    assert.match(botComment.body, /Описание PR в порядке/);
    assert.deepEqual(statuses, ["failure", "success", "success"]);
});
