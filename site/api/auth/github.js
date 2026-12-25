import crypto from "node:crypto";

export default function handler(req, res) {
  const clientId = process.env.GITHUB_CLIENT_ID;
  const clientSecret = process.env.GITHUB_CLIENT_SECRET;

  // If GitHub OAuth isn't configured yet on Vercel, fall back cleanly to the real GitHub repo page.
  if (!clientId || !clientSecret) {
    return res.redirect(302, "https://github.com/kailarysathwik-create/MDim");
  }

  const state = crypto.randomBytes(16).toString("hex");
  const proto = req.headers["x-forwarded-proto"] || "https";
  const host = req.headers["x-forwarded-host"] || req.headers.host;
  const redirectUri = `${proto}://${host}/api/auth/callback`;

  res.setHeader(
    "Set-Cookie",
    `mdim_oauth_state=${state}; HttpOnly; Path=/; Max-Age=300; SameSite=Lax; Secure`
  );

  const authUrl = new URL("https://github.com/login/oauth/authorize");
  authUrl.searchParams.set("client_id", clientId);
  authUrl.searchParams.set("redirect_uri", redirectUri);
  authUrl.searchParams.set("scope", "public_repo");
  authUrl.searchParams.set("state", state);

  return res.redirect(302, authUrl.toString());
}
