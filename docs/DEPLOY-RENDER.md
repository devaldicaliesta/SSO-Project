# Deploy uji coba ke Render + Supabase

Aplikasi berjalan sebagai satu Docker web service di **Render** (paket free) dari
`Dockerfile` yang sama, didefinisikan di `render.yaml`. Setiap push ke `master` men-deploy ulang.

Batasan paket free: layanan tidur setelah ±15 menit tanpa trafik (akses pertama sesudahnya
lambat), dan sesi login ikut hilang karena disimpan di memori. Cukup untuk uji coba.

## 1. Supabase

Siapkan connection string **Session pooler** (port 5432), lihat bagian 1 di
`DEPLOY-CLOUDFLARE.md`:

```
Host=<host session pooler>;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<password>;SSL Mode=Require;Maximum Pool Size=10
```

## 2. Kunci penanda token

Buat sekali, simpan di tempat aman, jangan di-commit:

```bash
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out signing.pem
```

## 3. Render

1. Daftar di render.com dengan akun GitHub, beri akses ke repo ini.
2. Dashboard → **New** → **Blueprint** → pilih repo ini (branch `master`).
3. Isi dua nilai yang diminta:
   - `ConnectionStrings__Sso`: connection string dari langkah 1.
   - `IdentityServer__SigningKeyPem`: seluruh isi `signing.pem` (termasuk baris `-----BEGIN/END`).
4. **Apply**. Build pertama ±10 menit; migrasi database jalan otomatis saat start.

Alamat publik (`https://sso-project-xxxx.onrender.com`) dipakai otomatis sebagai issuer OIDC
lewat `RENDER_EXTERNAL_URL`, jadi tidak perlu disetel.

## 4. Login pertama

Email `admin@fundadmin.local`. Password ada di Render → service → **Environment** →
`Admin__Password` (dibuat acak oleh Render). Saat login pertama Anda diminta mendaftarkan
MFA dan mengganti password.
