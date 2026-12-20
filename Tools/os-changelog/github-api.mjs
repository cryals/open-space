export function githubRequest(env, token = env.GH_TOKEN) {
    const repoUrl = env.GITHUB_API_URL + "/repos/" + env.GITHUB_REPOSITORY;
    return (path, method = "GET", data) => fetch(new URL(repoUrl + path), {
        method,
        headers: {
            Accept: "application/vnd.github+json",
            Authorization: "Bearer " + token,
            "Content-Type": "application/json",
        },
        body: JSON.stringify(data),
        signal: AbortSignal.timeout(30_000),
    });
}

export async function requireSuccess(response, action) {
    if (!response.ok)
        throw new Error(action + " (HTTP " + response.status + ").");
    return response.json();
}

export async function findBotComment(request, number, marker) {
    for (let page = 1; ; page++) {
        const path = "/issues/" + number + "/comments?per_page=100&page=" + page;
        const comments = await requireSuccess(await request(path), "Не удалось прочитать комментарии PR");
        const existing = comments.find(({ user, body }) =>
            user?.login === "github-actions[bot]" && body?.startsWith(marker));
        if (existing || comments.length < 100)
            return existing;
    }
}
