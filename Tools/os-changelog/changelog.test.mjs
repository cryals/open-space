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
    assert.match(feedback(result), /проверить это перед слиянием/);
});

test("indented Markdown code does not supply a changelog marker or entries", () => {
    const body = "## Тип PR\n- [x] Feature\n\n    :cl: example\n    - add: пример\n\t- fix: код";
    assert.deepEqual(description(body).entries, []);
    const normal = description(body + "\n\n:cl:\n- add: Запись\n    - fix: пример");
    assert.equal(normal.author, "pr-author");
    assert.deepEqual(normal.entries, [{ type: "Add", message: "Запись" }]);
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
    const live = {
        ...pr,
        merged: true,
        user: { login: "pr-author" },
        body: "## Медиа\nhttps://example.com/image.png\n## Тип PR\n- [x] Feature\n:cl:\n<!-- - add: hidden -->",
    };
    const fetch = t.mock.method(globalThis, "fetch", async (url) => {
        assert.equal(url.pathname, "/repos/owner/repo/pulls/42");
        return Response.json(live);
    });
    await publishChangelog(pr.number, env);
    assert.equal(fetch.mock.callCount(), 1);
});

test("Discord shortens long entries after the full game write and stops on uncertain delivery", async (t) => {
    const message = "Актуальная запись " + "😀".repeat(2200);
    const live = {
        ...pr,
        merged: true,
        user: { login: "pr-author" },
        base: { ref: "master" },
        body: "## Тип PR\n- [x] Feature\n:cl:\n- add: " + message,
    };
    const runEnv = { ...env, OS_CHANGELOG_DISCORD_WEBHOOK: "https://discord.com/api/webhooks/1/test" };
    let delivery;
    let gameYaml = seed;
    let gameWrites = 0;
    let discordPosts = 0;
    let gameRejected = true;
    let loseResponse = false;
    t.mock.method(globalThis, "fetch", async (url, { method, body: requestBody }) => {
        if (url.hostname === "discord.com") {
            ++discordPosts;
            assert.match(delivery.body, /discord:pending/);
            assert.equal(gameWrites > 0, true);
            assert.match(requestBody, /Актуальная запись/);
            const text = JSON.parse(requestBody).components[0].components.map(({ content }) => content ?? "").join("");
            assert.ok(text.length <= 4000);
            assert.ok(text.isWellFormed());
            assert.match(text, /Полный ченджлог в описании PR/);
            if (loseResponse)
                throw new Error("Connection reset");
            return Response.json({ id: "12345" });
        }
        const path = url.pathname.replace("/repos/owner/repo", "");
        if (path === "/pulls/42")
            return Response.json(live);
        if (path.includes("/contents/")) {
            if (method === "GET")
                return Response.json({ content: Buffer.from(gameYaml).toString("base64"), sha: "file-sha-" + gameWrites });
            if (gameRejected)
                return Response.json({}, { status: 500 });
            const { content, sha } = JSON.parse(requestBody);
            assert.equal(sha, "file-sha-" + gameWrites);
            gameYaml = Buffer.from(content, "base64").toString("utf8");
            ++gameWrites;
            assert.equal(yaml.load(gameYaml).Entries[0].changes[0].message, message);
            return Response.json({});
        }
        if (method === "GET")
            return Response.json(delivery ? [delivery] : []);
        delivery = {
            id: 100,
            user: { login: "github-actions[bot]" },
            body: JSON.parse(requestBody).body,
        };
        return Response.json(delivery);
    });

    await assert.rejects(publishChangelog(pr.number, runEnv), /HTTP 500/);
    assert.equal(discordPosts, 0);
    gameRejected = false;
    await publishChangelog(pr.number, runEnv);
    assert.match(delivery.body, /discord:sent:12345/);
    await publishChangelog(pr.number, runEnv);
    assert.deepEqual([gameWrites, discordPosts], [1, 1]);

    delivery = undefined;
    loseResponse = true;
    await assert.rejects(publishChangelog(pr.number, runEnv), /подтверждение публикации/);
    await assert.rejects(publishChangelog(pr.number, runEnv), /Результат предыдущей отправки.*неизвестен/);
    assert.deepEqual([gameWrites, discordPosts], [1, 2]);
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

test("a protected branch accumulates distinct entries in one open PR and starts a fresh batch after merge", async (t) => {
    const parsed = description(":cl:\n- remove: Старая панель");
    const sourcePr = { ...pr, base: { ref: "master" } };
    const laterPr = (number) => ({ ...sourcePr, number, html_url: "https://github.com/owner/repo/pull/" + number });
    const firstHead = "os-changelog-batch-42";
    const branches = new Map();
    let openPr;
    let baseYaml = seed;
    let baseSha = "base-sha";
    let writes = 0;
    let creates = 0;
    t.mock.method(globalThis, "fetch", async (url, { method, body: requestBody }) => {
        const path = url.pathname.replace("/repos/owner/repo", "");
        const body = requestBody ? JSON.parse(requestBody) : undefined;
        if (path === "/contents/Resources/Changelog/OpenSpaceChangelog.yml") {
            if (method === "GET") {
                const ref = url.searchParams.get("ref");
                const source = ref === "master" ? baseYaml : branches.get(ref);
                return Response.json({ content: Buffer.from(source).toString("base64"), sha: "file-sha-" + writes });
            }
            if (body.branch === "master")
                return Response.json({ message: "GH013: Changes must be made through a pull request." }, { status: 409 });
            assert.ok(branches.has(body.branch));
            assert.equal(body.sha, "file-sha-" + writes);
            branches.set(body.branch, Buffer.from(body.content, "base64").toString("utf8"));
            writes++;
            return Response.json({});
        }
        if (path === "/git/ref/heads/master")
            return Response.json({ object: { sha: baseSha } });
        if (path.startsWith("/git/ref/heads/"))
            return Response.json({}, { status: branches.has(path.split("/").at(-1)) ? 200 : 404 });
        if (path === "/git/refs") {
            assert.equal(body.sha, baseSha);
            branches.set(body.ref.split("/").at(-1), baseYaml);
            return Response.json({}, { status: 201 });
        }
        if (path === "/pulls/" + openPr?.number)
            return Response.json(openPr);
        assert.equal(path, "/pulls");
        if (method === "GET") {
            assert.equal(url.searchParams.get("base"), "master");
            assert.equal(url.searchParams.get("state"), "open");
            return Response.json(openPr ? [openPr] : []);
        }
        assert.equal(openPr, undefined);
        assert.equal(body.base, "master");
        assert.equal(readDescription(body.body, "bot").acceptsCla, false);
        openPr = {
            state: "open",
            number: 100 + ++creates,
            html_url: "https://github.com/owner/repo/pull/" + (100 + creates),
            head: { ref: body.head, repo: { full_name: "owner/repo" } },
        };
        return Response.json(openPr, { status: 201 });
    });
    await updateGameChangelog(sourcePr, parsed, env);
    assert.equal(openPr.head.ref, firstHead);
    await updateGameChangelog(sourcePr, parsed, env);
    assert.equal(writes, 1);
    branches.set(firstHead, seed);
    await updateGameChangelog(sourcePr, parsed, env);
    assert.equal(writes, 2);

    await updateGameChangelog(laterPr(44), parsed, env);
    assert.equal(creates, 1);
    assert.equal(openPr.head.ref, firstHead);
    baseYaml = branches.get(firstHead);
    assert.deepEqual(yaml.load(baseYaml).Entries.map(({ id, url }) => [id, url]),
        [[1, sourcePr.html_url], [2, laterPr(44).html_url]]);

    openPr = undefined;
    baseSha = "merged-batch-sha";
    await updateGameChangelog(laterPr(45), parsed, env);
    assert.equal(creates, 2);
    assert.equal(openPr.head.ref, "os-changelog-batch-45");
    const entries = yaml.load(branches.get(openPr.head.ref)).Entries;
    assert.deepEqual(entries.map(({ id, url }) => [id, url]),
        [[1, sourcePr.html_url], [2, laterPr(44).html_url], [3, laterPr(45).html_url]]);
});

test("the PR CI reports missing CLA and edits the original PR comment without publishing a SHA status", async (t) => {
    const selectedTypes = template.replace("[ ] Fix", "[x] Fix").replace("[ ] Tweak", "[x] Tweak");
    let body = selectedTypes;
    let botComment;
    t.mock.method(globalThis, "fetch", async (url, { method, body: requestBody }) => {
        url = url.href;
        if (url.endsWith("/pulls/42"))
            return Response.json({ state: "open", body, user: { login: "pr-author" }, head: { sha: "pr-head" } });
        assert.doesNotMatch(url, /\/statuses\//);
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
});
