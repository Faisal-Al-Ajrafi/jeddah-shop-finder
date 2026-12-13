# النشر على Windows Server (IIS)

موقع واحد في IIS يعرض الواجهة والـ API معاً، وقاعدة Oracle مثبّتة مباشرة على ويندوز (بدون Docker).

**المتطلبات:** Windows Server 2022 أو 2025، ذاكرة **8 GB أو أكثر**، صلاحية مدير (Administrator).

---

## 1. ثبّت البرامج (مرة واحدة)
افتح **PowerShell كمسؤول** (زر يمين ← Run as Administrator) ونفّذ بالترتيب:

### أ. IIS
```powershell
Install-WindowsFeature Web-Server, Web-WebSockets -IncludeManagementTools
```

### ب. ‏.NET 10 (‏SDK + Hosting Bundle)
```powershell
winget install Microsoft.DotNet.SDK.10
winget install Microsoft.DotNet.HostingBundle.10
iisreset
```
> إذا لم يكن `winget` موجوداً على الخادم، نزّلهما من https://dotnet.microsoft.com/download/dotnet/10.0
> (‏SDK ← Windows x64، و Hosting Bundle من قسم ASP.NET Core Runtime). ثبّت Hosting Bundle **بعد** IIS.

### ج. Node.js و Git
```powershell
winget install OpenJS.NodeJS.LTS
winget install Git.Git
```

### د. Oracle Database 23ai Free لويندوز
1. نزّله من https://www.oracle.com/database/free/get-started/ ← **Windows**.
2. فك الضغط وشغّل `setup.exe`، واكتب كلمة مرور لـ SYSTEM واحفظها (هي `-OraclePwd` لاحقاً).
3. اترك الإعدادات الافتراضية (المنفذ 1521، قاعدة `FREEPDB1`).

**بعد التثبيت أغلق PowerShell وافتحه من جديد كمسؤول** (ليتعرّف على الأوامر الجديدة)، وتأكد:
```powershell
dotnet --version; node --version; git --version; sqlplus -v
```

---

## 2. نزّل المشروع وانشره
```powershell
cd C:\
git clone https://github.com/Faisal-Al-Ajrafi/jeddah-shop-finder.git
cd jeddah-shop-finder
Set-ExecutionPolicy -Scope Process Bypass -Force
.\deploy\windows\deploy.ps1 -OraclePwd "كلمة_مرور_SYSTEM" -ArcGisKey "مفتاح_ArcGIS"
```
السكربت يعمل كل شيء: ينشئ مستخدم القاعدة والجداول، يحمّل بيانات جدة، يبني الواجهة، ينشر
الـ API في `C:\inetpub\jeddah-shop-finder`، ينشئ موقع IIS على المنفذ 80، ويفتح المنفذين 80 و 443
في جدار الحماية. في النهاية يطبع `{"status":"ok"}`.

افتح من أي جهاز: **`http://IP_الخادم/`**

> إذا كان الخادم عند مزوّد سحابي (Azure، AWS، …) افتح المنفذين 80 و 443 أيضاً في لوحة المزوّد
> (Network Security Group / Security Group).

---

## 3. رابط HTTPS (مستحسن)
تحتاج اسماً للموقع. بدون شراء دومين استخدم **sslip.io**: الـ IP بشرطات + `.sslip.io`
(مثلاً `20-74-10-5.sslip.io`).

1. أضف الاسم للموقع في IIS:
   ```powershell
   New-WebBinding -Name JeddahShopFinder -Protocol http -Port 80 -HostHeader "20-74-10-5.sslip.io"
   ```
2. نزّل **win-acme** من https://www.win-acme.com (‏x64 pluggable)، فك الضغط، وشغّل `wacs.exe` كمسؤول.
3. اختر **N** (Create certificate) ← اختر موقع **JeddahShopFinder** ← وافق على الشروط.

يصدر شهادة مجانية ويجدّدها تلقائياً. الرابط الدائم: **`https://20-74-10-5.sslip.io`**
— وأضفه في **Referrers** لمفتاح ArcGIS.

---

## تحديث التطبيق لاحقاً
بعد رفع تعديلات إلى GitHub، على الخادم (PowerShell كمسؤول):
```powershell
cd C:\jeddah-shop-finder
git pull
.\deploy\windows\deploy.ps1 -ArcGisKey "مفتاح_ArcGIS" -SkipDb
```
`-SkipDb` يحافظ على قاعدة البيانات كما هي ويحدّث الكود فقط.

## إذا ظهرت مشكلة
| العَرَض | الحل |
|---|---|
| ‏HTTP Error 500.19 أو 500.31 | ‏Hosting Bundle غير مثبّت أو ثُبّت قبل IIS: ثبّته من جديد ثم `iisreset` |
| الصفحة تفتح لكن "تعذّر الاتصال بالخادم" | افتح `http://localhost/api/health` على الخادم واقرأ الخطأ |
| ‏`sqlplus` غير معروف | أغلق PowerShell وافتحه من جديد بعد تثبيت Oracle |
| الخريطة رمادية | مفتاح ArcGIS خاطئ أو مقيّد: أضف رابط الموقع في Referrers |
