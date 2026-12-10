// Secrets are not in wrangler.jsonc, so `wrangler types` cannot see them.
interface SsoSecrets {
  SSO_DB_CONNECTION: string;
  OIDC_CLIENT_SECRET: string;
  ADMIN_PASSWORD: string;
  SIGNING_KEY_PEM: string;
  DUENDE_LICENSE_KEY?: string;
}
interface Env extends SsoSecrets {}
declare namespace Cloudflare {
  interface Env extends SsoSecrets {}
}
