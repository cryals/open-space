import { readFile, writeFile } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import yaml from "../os-changelog/node_modules/js-yaml/index.js";

const repository = process.env.GITHUB_REPOSITORY;
const version = process.env.GITHUB_SHA;
const api = (path) => JSON.parse(execFileSync("gh", ["api", path], { encoding: "utf8" }));
const releases = api(`repos/${repository}/releases?per_page=100`);
const previous = releases.find((release) => !release.draft && !release.prerelease &&
    release.tag_name.startsWith("build-") && release.tag_name !== `build-${version}`);
const current = yaml.load(await readFile("Resources/Changelog/OpenSpaceChangelog.yml", "utf8"));
let oldUrls = new Set();
if (previous) {
    const file = api(`repos/${repository}/contents/Resources/Changelog/OpenSpaceChangelog.yml?ref=${previous.tag_name}`);
    const old = yaml.load(Buffer.from(file.content, "base64").toString("utf8"));
    oldUrls = new Set(old.Entries.map((entry) => entry.url));
}
const entries = current.Entries.filter((entry) => !oldUrls.has(entry.url));
const headings = { Add: "Добавлено", Fix: "Исправлено", Tweak: "Изменено", Remove: "Удалено" };
const lines = [`Сборка **${version.slice(0, 12)}** · ${new Date().toISOString().slice(0, 10)}`, ""];
for (const [type, heading] of Object.entries(headings)) {
    const changes = entries.flatMap((entry) => entry.changes.filter((change) => change.type === type)
        .map((change) => `- ${change.message} ([#${entry.url.split("/").at(-1)}](${entry.url}))`));
    if (changes.length)
        lines.push(`### ${heading}`, "", ...changes.slice(0, 8),
            ...(changes.length > 8 ? [`- Ещё ${changes.length - 8} записей в игровом changelog.`] : []), "");
}
if (!entries.length)
    lines.push("Обновление сборки. Новых записей в игровом changelog нет.", "");
lines.push("### Запустить локалку", "",
    "1. Установите .NET Runtime 10 x64 и распакуйте серверный ZIP своей ОС.",
    "2. Запустите Robust.Server.exe в Windows или ./Robust.Server в Linux.",
    "3. Подключитесь через SS14 Launcher к ss14://localhost:1212.", "",
    "Клиент нужной версии лаунчер загрузит автоматически.", "",
    `[Инструкция и настройка Watchdog](https://github.com/${repository}/blob/build-${version}/Tools/github-release/README.md)`);
if (previous)
    lines.push("", `[Все коммиты сборки](https://github.com/${repository}/compare/${previous.tag_name}...build-${version})`);
await writeFile("release-notes.md", lines.join("\n") + "\n");
