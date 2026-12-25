export default async function handler(req, res) {
  res.setHeader("Cache-Control", "s-maxage=30, stale-while-revalidate=60");
  const oauthConfigured = Boolean(process.env.GITHUB_CLIENT_ID && process.env.GITHUB_CLIENT_SECRET);
  try {
    const r = await fetch("https://api.github.com/repos/kailarysathwik-create/MDim", {
      headers: {
        "User-Agent": "MDim-Website",
        "Accept": "application/vnd.github+json"
      }
    });
    if (!r.ok) {
      return res.status(200).json({
        stars: 0,
        forks: 0,
        repoUrl: "https://github.com/kailarysathwik-create/MDim",
        oauthConfigured,
        live: false
      });
    }
    const data = await r.json();
    return res.status(200).json({
      stars: Number(data.stargazers_count || 0),
      forks: Number(data.forks_count || 0),
      repoUrl: data.html_url || "https://github.com/kailarysathwik-create/MDim",
      oauthConfigured,
      live: true
    });
  } catch {
    return res.status(200).json({
      stars: 0,
      forks: 0,
      repoUrl: "https://github.com/kailarysathwik-create/MDim",
      oauthConfigured,
      live: false
    });
  }
}
