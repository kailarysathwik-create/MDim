export default async function handler(req, res) {
  const clientId = process.env.GITHUB_CLIENT_ID;
  const clientSecret = process.env.GITHUB_CLIENT_SECRET;
  const { code, state } = req.query || {};

  if (!clientId || !clientSecret || !code) {
    return res.redirect(302, "/?starred=config");
  }

  const cookies = Object.fromEntries(
    String(req.headers.cookie || "")
      .split(";")
      .map((c) => c.trim().split("="))
      .filter((p) => p.length === 2)
  );

  if (!state || !cookies.mdim_oauth_state || state !== cookies.mdim_oauth_state) {
    return res.redirect(302, "/?starred=state_error");
  }

  res.setHeader("Set-Cookie", "mdim_oauth_state=; HttpOnly; Path=/; Max-Age=0; SameSite=Lax; Secure");

  try {
    const tokenRes = await fetch("https://github.com/login/oauth/access_token", {
      method: "POST",
      headers: {
        "Accept": "application/json",
        "Content-Type": "application/json"
      },
      body: JSON.stringify({
        client_id: clientId,
        client_secret: clientSecret,
        code
      })
    });

    const tokenJson = await tokenRes.json();
    const accessToken = tokenJson?.access_token;
    if (!accessToken) {
      return res.redirect(302, "/?starred=denied");
    }

    // Star the repo using the VISITOR'S own authorized token, then immediately discard the token.
    const starRes = await fetch("https://api.github.com/user/starred/kailarysathwik-create/MDim", {
      method: "PUT",
      headers: {
        "Authorization": `Bearer ${accessToken}`,
        "Accept": "application/vnd.github+json",
        "User-Agent": "MDim-Website",
        "Content-Length": "0"
      }
    });

    if (starRes.ok || starRes.status === 204) {
      return res.redirect(302, "/?starred=1");
    }
    return res.redirect(302, "/?starred=error");
  } catch {
    return res.redirect(302, "/?starred=error");
  }
}
