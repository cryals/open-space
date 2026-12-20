import { readFile } from "node:fs/promises";
import { findBotComment, githubRequest, requireSuccess } from "./github-api.mjs";
import { readDescription } from "./pr-description.mjs";

const commentMarker = "<!-- os-pr-check -->";

export function feedback({ typeWarning, acceptsCla }) {
    const problems = [];
    if (typeWarning)
        problems.push(typeWarning + " Эта отметка нужна для публикации ченджлога.");
    if (!acceptsCla) {
        problems.push("В разделе «Лицензионное соглашение» нет подтверждения CLA. Ознакомьтесь с соглашением и поставьте галочку, если принимаете его условия. Сопровождающему нужно проверить это перед слиянием.");
    }
    if (!problems.length)
        return "Описание PR в порядке. Отмечен один тип и подтверждено лицензионное соглашение.";
    return "Проверьте описание PR.\n\n" + problems.map((problem) => "- " + problem).join("\n");
}

export async function check(number, env) {
    const request = githubRequest(env);
    const pr = await requireSuccess(await request("/pulls/" + number), "Не удалось прочитать PR");
    if (pr.state !== "open")
        return true;
    const description = readDescription(pr.body, pr.user.login);
    const { typeWarning, acceptsCla } = description;
    const message = feedback(description);
    console.log(message);

    const existing = await findBotComment(request, number, commentMarker);
    const body = commentMarker + "\n" + message;
    if (existing && existing.body !== body)
        await requireSuccess(await request("/issues/comments/" + existing.id, "PATCH", { body }), "Не удалось обновить комментарий проверки");
    else if (!existing && (typeWarning || !acceptsCla))
        await requireSuccess(await request("/issues/" + number + "/comments", "POST", { body }), "Не удалось опубликовать комментарий проверки");

    return acceptsCla;
}

if (import.meta.main) {
    const { number } = JSON.parse(await readFile(process.env.GITHUB_EVENT_PATH, "utf8"));
    if (!await check(number, process.env))
        process.exitCode = 1;
}
