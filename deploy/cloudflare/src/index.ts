import { Container, getContainer } from "@cloudflare/containers";

export class SsoContainer extends Container {
  defaultPort = 8080;
  // Sessions live in container memory, so sleeping logs everyone out. One hour of
  // inactivity is a reasonable idle timeout for an admin console.
  sleepAfter = "1h";

  constructor(ctx: DurableObjectState<{}>, env: Env) {
    super(ctx, env);
    this.envVars = {
      ConnectionStrings__Sso: env.SSO_DB_CONNECTION,
      Oidc__Authority: env.PUBLIC_URL,
      Oidc__ClientSecret: env.OIDC_CLIENT_SECRET,
      Admin__Email: env.ADMIN_EMAIL,
      Admin__Password: env.ADMIN_PASSWORD,
      IdentityServer__SigningKeyPem: env.SIGNING_KEY_PEM,
      Duende__LicenseKey: env.DUENDE_LICENSE_KEY ?? "",
    };
  }
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);
    const publicUrl = new URL(env.PUBLIC_URL);

    // The OIDC issuer and cookies are bound to one origin; send any other hostname
    // (preview URLs, a second route) to it instead of failing mid-login.
    if (url.host !== publicUrl.host) {
      return Response.redirect(publicUrl.origin + url.pathname + url.search, 308);
    }

    // The container is reachable only through this Worker, so these headers are
    // authoritative: overwrite whatever the client sent.
    const headers = new Headers(request.headers);
    headers.set("X-Forwarded-Proto", "https");
    headers.set("X-Forwarded-Host", url.host);
    headers.set("X-Forwarded-For", request.headers.get("CF-Connecting-IP") ?? "");

    const forwarded = new Request(request, { headers, redirect: "manual" });
    return getContainer(env.SSO).fetch(forwarded);
  },
} satisfies ExportedHandler<Env>;
