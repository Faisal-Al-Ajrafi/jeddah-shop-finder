# أين أفتح محلي في جدة؟ — Jeddah Shop Finder

خريطة تساعد من يريد فتح محل على اختيار **أفضل موقع** في جدة.
تختار نوع النشاط (مقهى، مطعم، صيدلية، بقالة، حلاق، مغسلة ملابس) والحي، فيقيّم التطبيق كل
خلية سداسية بحجم ~400 م حسب:

- **الطلب:** عدد السكان، والأماكن الجاذبة القريبة (مولات، مستشفيات، جامعات، مدارس، مساجد، مكاتب)
- **المنافسة:** عدد المحلات من نفس النوع ضمن 500 م (تُخصم من الدرجة)
- **الوصول:** المسافة إلى أقرب طريق رئيسي

ثم يعرض **أفضل 5 مواقع** مع سبب كل واحد، ويمكنك تغيير أهمية كل عامل من أشرطة "ما الأهم لك؟"،
وطباعة تقرير PDF.

**التقنيات:** Oracle Database Free (Oracle Spatial) في Docker · ‏.NET 10 Web API ·
React 19 + Vite + MUI + TanStack Query · ‏ArcGIS Maps SDK for JavaScript · بيانات مفتوحة
من OpenStreetMap و Kontur Population.

---

## التشغيل السريع (بالبيانات الجاهزة)

بيانات جدة المجهّزة موجودة في `data/jeddah`، فلا تحتاج تنزيل خرائط أو تجهيزها.

### المتطلبات
Docker Desktop · ‏.NET 10 SDK · ‏Node.js 20 أو أحدث · حساب مجاني في
[ArcGIS Location Platform](https://location.arcgis.com) لمفتاح الخريطة.

### 1. قاعدة البيانات
```powershell
copy .env.example .env
docker login container-registry.oracle.com   # حساب Oracle مجاني + الموافقة على ترخيص صورة database/free
docker compose up -d
```
انتظر حتى تظهر `(healthy)` في `docker ps` (أول مرة تأخذ بضع دقائق)، ثم:
```powershell
docker exec -it shopfinder-oracle sqlplus system/ShopFinder_123@FREEPDB1 '@/opt/shopfinder/db/create-user.sql'
docker exec -it shopfinder-oracle sqlplus shopfinder/ShopFinder_123@FREEPDB1 '@/opt/shopfinder/db/schema.sql'
```
> في PowerShell ضع الجزء الذي يبدأ بـ `@` بين علامتي تنصيص مفردة كما هو مكتوب.

### 2. تحميل البيانات
```powershell
cd backend
dotnet run --project ShopFinder.Import -- ../data/jeddah
docker exec -it shopfinder-oracle sqlplus shopfinder/ShopFinder_123@FREEPDB1 '@/opt/shopfinder/db/hex-stats.sql'
```
الأمر الأول يحمّل الأحياء والسكان والمحلات والطرق (حوالي 144 حياً)، والثاني يحسب مسبقاً
المحلات والطرق القريبة من كل خلية (ثوانٍ). أعد الثاني كلما أعدت الأول.

### 3. الخادم (API)
```powershell
cd backend
dotnet run --project ShopFinder.Api        # http://localhost:5080
```

### 4. الواجهة
أنشئ الملف `frontend/.env.local` (لاحظ النقطة في أوله) وضع فيه مفتاحك، بصلاحية **Basemap styles**:
```
VITE_ARCGIS_API_KEY=مفتاحك
```
ثم:
```powershell
cd frontend
npm install
npm run dev                                 # http://localhost:5173
```

---

## مشاركة التطبيق برابط مؤقت
مع تشغيل Docker والـ API والواجهة:
```powershell
winget install Cloudflare.cloudflared
cloudflared tunnel --url http://localhost:5173
```
يطبع رابطاً ينتهي بـ `trycloudflare.com` يفتحه أي أحد. يعمل ما دام جهازك شغّالاً، ويتغير مع كل تشغيل.
يُنصح بحصر مفتاح ArcGIS على روابطك من خانة **Referrers** في إعدادات المفتاح.

---

## كيف تُحسب الدرجة
لكل خلية داخل الحي (الخلية تتبع الحي الذي يقع فيه مركزها):

```
الطلب     = 0.6 × السكان (مُطبَّع داخل الحي) + 0.4 × الأماكن الجاذبة (مُطبَّعة داخل الحي)
            أوزان الأماكن: مول 5، مستشفى 4، جامعة 4، مدرسة 2، عيادة/مسجد/مكتب 1
المنافسة  = عدد المنافسين ضمن 500 م على مقياس ثابت: 0 = 0، 1 = 0.2، 5 أو أكثر = 1
الوصول    = 1 − المسافة لأقرب طريق رئيسي (مُطبَّعة داخل الحي)

الدرجة    = و₁ × الطلب − و₂ × المنافسة + و₃ × الوصول     (افتراضياً 45% / 35% / 20%)
```
- **الرقم المعروض** (من 100) على مقياس ثابت يمكن مقارنته بين الأحياء.
- **ألوان الخريطة** مقارنةً بباقي خلايا الحي نفسه.

الكود: `backend/ShopFinder.Core/ScoreCalculator.cs` (مع اختبارات في `ShopFinder.Tests`)،
والاستعلام المكاني في `backend/ShopFinder.Api/Scoring/ScoreQuery.sql` و `db/hex-stats.sql`.

---

## هيكل المشروع
```
docker-compose.yml          Oracle Database Free
data/jeddah/                بيانات جدة الجاهزة (GeoJSONSeq)
data/prepare.ps1            لإعادة تجهيز البيانات من الصفر (اختياري، يحتاج GDAL)
db/                         إنشاء المستخدم، الجداول، الحساب المسبق للخلايا
backend/ShopFinder.Core     تصنيف وسوم OSM + حساب الدرجة
backend/ShopFinder.Import   تحميل GeoJSONSeq إلى Oracle
backend/ShopFinder.Api      /api/categories · /api/districts · /api/score · /api/health
backend/ShopFinder.Tests    اختبارات xUnit
frontend/                   React + ArcGIS، واجهة عربية من اليمين لليسار
```

## الاختبارات
```powershell
cd backend;  dotnet test
cd frontend; npx playwright install chromium; npm run e2e   # يستخدم API وهمياً، لا يحتاج قاعدة بيانات
```

## إعادة تجهيز البيانات من الصفر (اختياري)
يحتاج GDAL (`ogr2ogr`، يأتي مع QGIS أو OSGeo4W). نزّل ملف السعودية من
[Kontur Population على HDX](https://data.humdata.org/organization/kontur) إلى `data/raw/`، ثم:
```powershell
cd data
./prepare.ps1                     # ينزّل خريطة OSM للخليج ويقصّها على جدة → data/out
cd ../backend
dotnet run --project ShopFinder.Import -- ../data/out
```
أحياء جدة في OSM مسجّلة بمستوى `admin_level=10` (الافتراضي في السكربت).

## حدود معروفة
- تغطية المحلات في OpenStreetMap لجدة ناقصة (خصوصاً المقاهي والحلاقين)، فأعداد المنافسين أقل من
  الواقع. اعتبر الدرجة **مؤشراً يساعدك، وليس حكماً نهائياً**.
- لا يشمل حالياً أسعار الإيجار، ولا تسجيل الدخول، ولا استضافة دائمة.

## البيانات والترخيص
- خرائط ومحلات وطرق وأحياء: © مساهمو [OpenStreetMap](https://www.openstreetmap.org/copyright) — ‏ODbL
- السكان: [Kontur Population](https://data.humdata.org/organization/kontur) — ‏CC BY 4.0
- الخريطة الأساسية: Esri / ArcGIS Location Platform
