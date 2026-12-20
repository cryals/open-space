import { readFile } from "node:fs/promises";
import { readDescription } from "./pr-description.mjs";

const commentMarker = "<!-- os-pr-check -->";
const statusContext = "os-pr-check / CLA";

export function feedback({ typeWarning, acceptsCla }) {
    const problems = [];
    if (typeWarning)
        problems.push(typeWarning + " Эта отметка нужна для публикации ченджлога.");
    if (!acceptsCla) {
        problems.push("В разделе «Лицензионное соглашение» нет подтверждения CLA. Ознакомьтесь с соглашением и поставьте галочку, если принимаете его условия. До этого PR нельзя влить.");
    }
    if (!problems.length)
        return "Описание PR в порядке. Отмечен один тип и подтверждено лицензионное соглашение.";
    return "Проверьте описание PR.\n\n" + problems.map((problem) => "- " + problem).join("\n");
}

export async function check(number, env) {
    const repoUrl = env.GITHUB_API_URL + "/repos/" + env.GITHUB_REPOSITORY;
    const api = async (path, method = "GET", data) => {
        const response = await fetch(repoUrl + path, {
            method,
            headers: {
                Accept: "application/vnd.github+json",
                Authorization: "Bearer " + env.GH_TOKEN,
                "Content-Type": "application/json",
            },
            body: JSON.stringify(data),
            signal: AbortSignal.timeout(30_000),
        });
        if (!response.ok)
            throw new Error("GitHub API: " + method + " " + path + " вернул HTTP " + response.status + ".");
        return response.json();
    };

    const pr = await api("/pulls/" + number);
    if (pr.state !== "open")
        return true;
    const description = readDescription(pr.body, pr.user.login);
    const { typeWarning, acceptsCla } = description;
    const message = feedback(description);
    console.log(message);

    // pull_request_target runs against the repository's default branch. The required status belongs on the PR head.
    await api("/statuses/" + pr.head.sha, "POST", {
        state: acceptsCla ? "success" : "failure",
        context: statusContext,
        description: acceptsCla ? typeWarning || "Лицензионное соглашение подтверждено." : "Подтвердите лицензионное соглашение в описании PR.",
        target_url: env.GITHUB_SERVER_URL + "/" + env.GITHUB_REPOSITORY + "/actions/runs/" + env.GITHUB_RUN_ID,
    });

    const commentsPath = "/issues/" + number + "/comments";
    let existing;
    for (let page = 1; !existing; page++) {
        const comments = await api(commentsPath + "?per_page=100&page=" + page);
        existing = comments.find(({ user, body }) =>
            user?.login === "github-actions[bot]" && body?.startsWith(commentMarker));
        if (comments.length < 100)
            break;
    }
    const body = commentMarker + "\n" + message;
    if (existing && existing.body !== body)
        await api("/issues/comments/" + existing.id, "PATCH", { body });
    else if (!existing && (typeWarning || !acceptsCla))
        await api(commentsPath, "POST", { body });

    return acceptsCla;
}

if (import.meta.main) {
    const { number } = JSON.parse(await readFile(process.env.GITHUB_EVENT_PATH, "utf8"));
    if (!await check(number, process.env))
        process.exitCode = 1;
}
