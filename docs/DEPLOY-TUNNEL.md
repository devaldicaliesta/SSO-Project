# Uji coba di komputer sendiri + Cloudflare Tunnel

Aplikasi berjalan di Docker di komputer Anda. `cloudflared` membuka **Quick Tunnel** sehingga
aplikasi bisa diakses dari internet di `https://<nama-acak>.trycloudflare.com`, gratis dan tanpa
domain. Database tetap Supabase.

Batasan: hanya online selama komputer dan Docker menyala. Alamat berubah setiap kali tunnel
dijalankan ulang; aplikasi ikut membaca alamat baru otomatis saat start.

## Yang dibutuhkan

- Docker Desktop (Windows/macOS) atau Docker Engine + Compose (Linux).
- Repo ini di komputer Anda (`git clone`).
- Connection string Supabase **Session pooler** (port 5432), lihat bagian 1 di `DEPLOY-CLOUDFLARE.md`.

## 1. Isi `.env`

Salin `deploy/tunnel/.env.example` menjadi `deploy/tunnel/.env`, lalu isi. Nilai acak bisa dibuat
dengan Docker (berlaku di PowerShell maupun bash):

```bash
docker run --rm alpine sh -c "head -c 36 /dev/urandom | base64"
```

```bash
docker run --rm alpine sh -c "apk add -q openssl >/dev/null && openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 2>/dev/null | base64 -w0"
```

Hasil perintah pertama untuk `Oidc__ClientSecret`, hasil kedua untuk `IdentityServer__SigningKeyPem`.
Simpan `.env` baik-baik: mengganti signing key membuat token lama tidak berlaku.

## 2. Jalankan

```bash
cd deploy/tunnel
docker compose up -d --build
docker compose logs -f app
```

Build pertama ±5–10 menit. Tunggu baris `SSO bisa dibuka di: https://….trycloudflare.com`, lalu
buka alamat itu.

## 3. Login pertama

Email dan password dari `Admin__Email` / `Admin__Password`. Anda diminta mendaftarkan MFA lalu
mengganti password.

## Perintah lain

| Tujuan | Perintah (di `deploy/tunnel`) |
| --- | --- |
| Lihat alamat publik | `docker compose logs app` (cari baris "SSO bisa dibuka di") |
| Hentikan | `docker compose down` |
| Perbarui ke kode terbaru | `git pull` lalu `docker compose up -d --build` |
| Alamat berubah / tunnel macet | `docker compose restart` |
