# سیستم مدیریت انبار - Warehouse Management System

یک سیستم کامل مدیریت مواد اولیه انبار با تکنولوژی Blazor Server و .NET 8

---

## 🚀 اجرا با Docker (توصیه شده)

### پیش‌نیازها
- Docker Desktop یا Docker Engine
- Docker Compose

### مراحل اجرا

```bash
# ۱. وارد پوشه پروژه شوید
cd WarehouseApp

# ۲. Build و اجرا
docker-compose up -d --build

# ۳. مشاهده لاگ‌ها
docker-compose logs -f
```

برنامه روی آدرس زیر در دسترس است:
```
http://[IP-سرور]:8080
```

---

## 👤 کاربران پیش‌فرض

| نام کاربری | رمز عبور | سطح دسترسی |
|------------|----------|------------|
| admin | admin123 | مدیر (کامل) |
| operator | op123 | اپراتور |

**⚠️ حتماً رمز عبور پیش‌فرض را تغییر دهید!**

---

## 🔐 سطوح دسترسی

### مدیر (Admin)
- مدیریت مواد اولیه (افزودن، ویرایش، حذف)
- تعیین قیمت و حد هشدار موجودی
- ثبت ورود مواد به انبار با تاریخ ورود و انقضا
- مشاهده تمام گزارشات و هشدارها

### اپراتور (Operator)
- ثبت خروج مواد از انبار
- مشاهده موجودی و تاریخچه
- مشاهده هشدارها

---

## 📦 امکانات سیستم

- **داشبورد**: نمای کلی موجودی، ارزش انبار، هشدارهای فعال
- **مواد اولیه**: مدیریت کامل مواد با واحد و قیمت
- **واحدهای کالا**: هر کالا یک «واحد موجودی» دارد که انبار با آن شمرده می‌شود (مثلاً کارتن) و یک «واحد رسپی» برای قیمت و هزینه (مثلاً کیلوگرم).
  بقیه‌ی واحدها نسبت به هم تعریف می‌شوند: ۱ کارتن = ۶ شانه، ۱ شانه = ۳۰ عدد، ۱ عدد ≈ ۷۰ گرم (تقریبی).
  رابطه‌های تقریبی فقط روی قیمت اثر دارند و موجودی و سوابق را تغییر نمی‌دهند.
- **ورود به انبار**: ثبت مقدار + واحد + مبلغ کل فاکتور؛ قیمت هر کارتن، شانه، عدد و کیلو خودکار نمایش داده می‌شود
- **خروج از انبار**: ثبت برداشت با نام کاربر و تاریخ
- **هشدارها**:
  - موجودی کم‌تر از حد تعریف‌شده
  - مواد در آستانه انقضا (کمتر از ۷ روز)
  - مواد منقضی‌شده
- **تاریخچه**: تمام ورودی‌ها و خروجی‌ها

---

## 📱 پیامک هشدار (آسانک)

همه‌ی رمزها (دیتابیس و پنل پیامک) فقط در فایل `.env` کنار `docker-compose.yml` هستند؛ این فایل در گیت ذخیره نمی‌شود.
از روی نمونه بسازید: `cp .env.example .env` و مقدارها را پر کنید:
```
DB_CONNECTION=Server=sql2019,1433;Database=WarehouseDB;User Id=sa;Password=...;TrustServerCertificate=True;
SMS_USERNAME=haveshapp
SMS_PASSWORD=...   # رمز پنل آسانک
API_CODE=...       # کد API پنل آسانک
SMS_SOURCE=989982008512
```
گیرنده‌ها، ساعت خلاصه‌ی روزانه و پیامک فوری از صفحه‌ی «هشدارها» (فقط مدیر) تنظیم می‌شوند.
متن پیامک کوتاه و کدی است: `WH 0710 / L3:01014,01038 / E1:01100 / X0` — L موجودی کم، E در آستانه‌ی انقضا، X منقضی.

---

## 💾 ذخیره‌سازی داده

داده‌ها در SQL Server (کانتینر `sql2019` روی شبکه‌ی `shared-network`) نگه داشته می‌شوند. رشته‌ی اتصال در `docker-compose.yml` است.

هنگام اجرای نسخه‌ی جدید، ساختار دیتابیس و داده‌ها خودکار ارتقا داده می‌شوند (`Data/DatabaseSchemaUpgrader.cs` و `Data/StockUnitMigration.cs`).
**قبل از به‌روزرسانی حتماً بکاپ بگیرید:**
```bash
docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P '<password>' -C \
  -Q "BACKUP DATABASE WarehouseDB TO DISK='/var/opt/mssql/backup/WarehouseDB_before_update.bak' WITH INIT"
```

---

## 🔧 توقف و راه‌اندازی مجدد

```bash
# توقف
docker-compose down

# راه‌اندازی مجدد (بدون از دست دادن داده)
docker-compose up -d

# حذف کامل با داده‌ها
docker-compose down -v
```

---

## 🛠️ اجرا بدون Docker (توسعه)

```bash
dotnet restore
dotnet run
```
آدرس: `http://localhost:5000`

---

## ساختار پروژه

```
WarehouseApp/
├── Models/          # مدل‌های داده
├── Data/            # DbContext و مقداردهی اولیه
├── Services/        # سرویس‌های تجاری
├── Shared/          # کامپوننت‌های Blazor
│   ├── LoginPage.razor
│   ├── MainLayout.razor
│   ├── DashboardPage.razor
│   ├── MaterialsPage.razor
│   ├── StockEntryPage.razor
│   ├── WithdrawalPage.razor
│   ├── AlertsPage.razor
│   └── HistoryPage.razor
├── wwwroot/css/     # استایل‌ها
├── Dockerfile
├── docker-compose.yml
└── Program.cs
```

## دسترسی از اینترنت و اپ اندروید

- **آدرس اینترنتی:** `https://anbar.nansami.ir` (رکورد A در Cloudflare، حالت DNS only، به IP عمومی نانوایی).
- **nginx:** کانفیگ جداگانه ندارد. `nginx-proxy` روی سرور از روی `VIRTUAL_HOST` در `docker-compose.yml` مسیر را می‌سازد و `nginx-letsencrypt` گواهی می‌گیرد. کافی است در `.env` سرور `PUBLIC_HOST` و `LETSENCRYPT_EMAIL` را بگذارید و deploy کنید.
- **سلامت:** `/health` جواب `Healthy` می‌دهد.
- **اپ اندروید:** سورس در `android/` است (WebView ساده، اول `http://172.16.2.154:9095` و اگر جواب نداد `https://anbar.nansami.ir`). فایل ساخته‌شده را در `wwwroot/app/anbar-sami.apk` بگذارید؛ از صفحهٔ `/app` دانلود می‌شود.
  - ساخت: `cd android && gradlew assembleRelease` (روی کامپیوتر توسعه با Android SDK). خروجی: `android/app/build/outputs/apk/release/app-release.apk`.
  - کلید امضا در `%USERPROFILE%\.anbar-android\` است و در git نیست. از آن نسخهٔ پشتیبان نگه دارید؛ بدون همین کلید نسخهٔ جدید روی قبلی نصب نمی‌شود.
- **ورود:** «مرا به خاطر بسپار» ورود را ۳۰ روز روی همان مرورگر/گوشی نگه می‌دارد. عوض شدن رمز کاربر یا غیرفعال شدنش آن را باطل می‌کند.
