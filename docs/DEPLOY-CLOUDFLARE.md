# Deploy ke Cloudflare Containers + Supabase

Aplikasi (BFF + IdentityServer + Blazor WASM) berjalan sebagai satu container di
**Cloudflare Containers**. Sebuah Worker (`deploy/cloudflare/`) menerima request,
menetapkan header `X-Forwarded-*`, lalu meneruskannya ke container. Database memakai
**Supabase (PostgreSQL)**. Deploy berjalan otomatis lewat GitHub Actions setiap push
ke `master` (`.github/workflows/deploy-cloudflare.yml`).

## Prasyarat

- Akun Cloudflare dengan paket **Workers Paid** (Containers tidak tersedia di paket gratis).
- Proyek **Supabase**.
- (Produksi) Lisensi **Duende** untuk IdentityServer dan BFF. Edisi Community gratis
  untuk usaha dengan pendapatan di bawah batas yang ditetapkan Duende; tanpa lisensi
  aplikasi tetap jalan tetapi mencatat peringatan bahwa ini hanya untuk development/testing.

## 1. Supabase

1. Buat proyek, catat password database.
2. Project → **Connect** → **Session pooler** (IPv4, port 5432). Jangan pakai transaction
   pooler (6543): EF Core memakai prepared statement.
3. Ubah ke format Npgsql:

   ```
   Host=aws-0-<region>.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<password>;SSL Mode=Require;Maximum Pool Size=10
   ```

Tabel dibuat otomatis saat container start (migrasi EF) di schema **`sso`**, bukan
`public`, sehingga tidak terekspos lewat Data API Supabase.

## 2. Secret GitHub

Repo → Settings → Secrets and variables → Actions → **New repository secret**:

| Secret | Isi |
| --- | --- |
| `CLOUDFLARE_API_TOKEN` | Token dengan izin *Workers Scripts: Edit*, *Containers: Edit*, *Account Settings: Read* |
| `CLOUDFLARE_ACCOUNT_ID` | Account ID Cloudflare |
| `SSO_DB_CONNECTION` | Connection string Supabase di atas |
| `OIDC_CLIENT_SECRET` | String acak panjang, mis. `openssl rand -base64 48` |
| `ADMIN_PASSWORD` | Password awal admin (≥12 karakter, kombinasi); wajib diganti saat login pertama |
| `SIGNING_KEY_PEM` | Kunci RSA penanda token: `openssl genrsa 2048` (seluruh isi PEM) |
| `DUENDE_LICENSE_KEY` | Opsional, lisensi Duende |

Tab **Variables**: `PUBLIC_URL` = alamat publik aplikasi tanpa `/` di akhir, misalnya
`https://sso-project.<subdomain>.workers.dev` atau domain sendiri. Nilai ini menjadi
issuer OIDC dan redirect URI, jadi harus persis alamat yang dibuka pengguna.

> `SIGNING_KEY_PEM` dan kunci Data Protection (di tabel `sso."DataProtectionKeys"`)
> jangan pernah diganti sembarangan: mengganti kunci penanda membatalkan semua sesi,
> kehilangan kunci Data Protection membuat rahasia MFA semua user tidak terbaca.

## 3. Deploy

Push ke `master` atau jalankan workflow **Deploy to Cloudflare** secara manual
(Actions → Deploy to Cloudflare → Run workflow). Deploy pertama membangun image
Docker dan bisa memakan beberapa menit; request pertama setelah container tidur
juga butuh beberapa detik untuk start.

## Batasan saat ini

- Sesi BFF dan grant IdentityServer masih disimpan di memori container. Karena itu
  `max_instances` = 1, dan pengguna harus login ulang setelah container tidur
  (`sleepAfter` = 1 jam tanpa aktivitas) atau setelah deploy baru. Langkah lanjutan:
  pindahkan ke store EF (Duende operational store + BFF server-side session store).
- Kunci Data Protection tersimpan di database tanpa enkripsi tambahan; siapa pun yang
  punya akses penuh ke database bisa membuka rahasia MFA. Batasi akses database.
