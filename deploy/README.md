# النشر الدائم على Oracle Cloud (مجاني)

خادم واحد من فئة Always Free يشغّل كل شيء داخل Docker:
قاعدة Oracle + الـ API + الواجهة، مع **Caddy** الذي يعطي رابط **HTTPS** ثابتاً تلقائياً.

## 1. أنشئ الخادم (مرة واحدة)
في [cloud.oracle.com](https://cloud.oracle.com):

1. **Compute ← Instances ← Create instance**
2. **Image:** ‏Canonical **Ubuntu 24.04**
3. **Shape:** ‏**Ampere ← VM.Standard.A1.Flex**، واختر **2 OCPU** و **12 GB** ذاكرة (ضمن المجاني).
   - لا تختر AMD Micro (‏1 GB)، لا يكفي لقاعدة Oracle.
   - إذا ظهرت رسالة "Out of capacity"، جرّب منطقة توفّر (Availability Domain) أخرى أو أعد المحاولة لاحقاً.
4. **Networking:** اترك الافتراضي، وتأكد أن **Assign a public IPv4 address** مفعّل.
5. **Add SSH keys:** اختر **Generate a key pair** ونزّل **المفتاح الخاص** (Save private key) واحفظه.
6. **Create**، ثم انسخ **Public IP address** من صفحة الخادم.

### افتح المنفذين 80 و 443
صفحة الخادم ← **Subnet** ← **Security Lists** ← **Default Security List** ← **Add Ingress Rules**:
- Source CIDR: ‏`0.0.0.0/0` · Destination Port: ‏`80,443` · ‏Protocol: ‏TCP

## 2. ادخل الخادم وجهّزه
من PowerShell على جهازك (ضع مسار المفتاح والـ IP):
```powershell
ssh -i "C:\Users\mtmrd\Downloads\ssh-key.key" ubuntu@IP_الخادم
```
> إذا اشتكى من صلاحيات الملف: `icacls "مسار_المفتاح" /inheritance:r /grant:r "$($env:USERNAME):R"`

داخل الخادم:
```bash
# Docker
curl -fsSL https://get.docker.com | sudo sh
sudo usermod -aG docker ubuntu && newgrp docker

# جدار الحماية في صور Ubuntu من Oracle يمنع 80/443 افتراضياً
sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 80 -j ACCEPT
sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 443 -j ACCEPT
sudo netfilter-persistent save

# المشروع
git clone https://github.com/Faisal-Al-Ajrafi/jeddah-shop-finder.git
cd jeddah-shop-finder
cp deploy/.env.example deploy/.env
nano deploy/.env
```
في `deploy/.env` عبّئ:
- `ORACLE_PWD` كلمة مرور قوية لقاعدة البيانات
- `VITE_ARCGIS_API_KEY` مفتاح ArcGIS
- `SITE_ADDRESS` = عنوان الخادم بشرطات بدل النقاط + `.sslip.io`، مثلاً `129-151-10-20.sslip.io`

(احفظ في nano بـ Ctrl+O ثم Enter، واخرج بـ Ctrl+X.)

## 3. شغّل
```bash
docker login container-registry.oracle.com
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
bash deploy/setup.sh
```
البناء الأول وإقلاع Oracle يأخذان 10–15 دقيقة. في النهاية يطبع الرابط:
**`https://129-151-10-20.sslip.io`** — ثابت، يعمل 24 ساعة، ولا يحتاج جهازك.

أضف هذا الرابط في **Referrers** لمفتاح ArcGIS.

## تحديث التطبيق لاحقاً
بعد رفع تعديلات إلى GitHub:
```bash
cd ~/jeddah-shop-finder
git pull
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env up -d --build
```
البيانات تبقى محفوظة (لا تحتاج `setup.sh` مرة ثانية).

## أوامر مفيدة
```bash
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env ps        # الحالة
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env logs api   # سجل الـ API
```
