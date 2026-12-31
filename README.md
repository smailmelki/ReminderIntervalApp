# تذكيري — ReminderIntervalApp

تطبيق أندرويد باللغة العربية (واجهة RTL) مبني باستخدام **.NET MAUI (.NET 10)**، يعمل كمنبه صوتي متكرر في الخلفية وفق فترة زمنية يحددها المستخدم مع دعم تحديد أوقات العمل اليومية.

## آخر إصدار

- **الإصدار**: `v1.0.4` (`versionCode: 5`)
- **معرّف الحزمة**: `com.melki.reminderinterval`
- **الحد الأدنى لنظام أندرويد**: Android 8.0 (API 26)
- **بصمة شهادة التوقيع (SHA-256)**: `8df5306937c469bfd2348632e965e58432c9873a944bccc8efe74d7316f48cc5`

### روابط التحميل المباشر
- **عبر MelkiApps-Releases**: [صفحة الإصدار ReminderIntervalApp-v1.0.4](https://github.com/smailmelki/MelkiApps-Releases/releases/tag/ReminderIntervalApp-v1.0.4) | [تحميل APK](https://github.com/smailmelki/MelkiApps-Releases/releases/download/ReminderIntervalApp-v1.0.4/ReminderIntervalApp-v1.0.4.apk)
- **عبر مستودع المشروع**: [صفحة الإصدار v1.0.4](https://github.com/smailmelki/ReminderIntervalApp/releases/tag/v1.0.4) | [تحميل APK](https://github.com/smailmelki/ReminderIntervalApp/releases/download/v1.0.4/com.melki.reminderinterval-Signed.apk)
- **سجل الإصدارات المركزي**: [releases.json](https://github.com/smailmelki/MelkiApps-Releases/blob/main/releases.json)
- **بصمة SHA-256 لملف APK**: `769c129a69dd9c18fd7239c51429b8ffabf691d87b74662fa08b0bf346cbe45a`

## المميزات

### 1. عدّاد تنازلي وتحكم فوري
- عرض الحالة المباشرة (متوقف / نشط / في انتظار الفترة) والوقت المتبقي وموعد التنبيه التالي.
- أزرار واضحة لبدء التذكير وإيقافه، وزر **إيقاف الصوت فوراً** أثناء تشغيل النغمة.

### 2. فترة تكرار مرنة
- اختيارات سريعة: **1 دقيقة، 5 دقائق، 10 دقائق، 15 دقيقة، 30 دقيقة، ساعة**.
- فترة مخصصة بالساعات والدقائق من **1 دقيقة حتى 1440 دقيقة (24 ساعة)**.

### 3. أوقات عمل التذكير (جديد في v1.0.4)
- تقييد تشغيل التذكير ضمن فترة زمنية يومية محددة فقط، مع عرض حالة «في انتظار الفترة» خارج النطاق.
- أزرار اختيار سريع:
  - **النهار**: `08:00` – `20:00`
  - **العمل**: `09:00` – `17:00`
  - **ممتد**: `08:00` – `22:00`
- دعم الفترات التي تعبر منتصف الليل (مثل `22:00` – `06:00`)، واعتبار تساوي وقت البداية والنهاية تشغيلاً على مدار 24 ساعة.
- احترام أوقات العمل في `AlarmReceiver`، وعند إعادة تشغيل الهاتف أو تغيير الوقت/المنطقة الزمنية، وفي نص الإشعار.

### 4. إعدادات الصوت
- نغمات مدمجة: **نغمة الرنين الدافئة (افتراضي)**، **جرس هادئ مزدوج**، **تنبيه رقمي واضح**.
- دعم **نغمة إشعارات النظام** أو اختيار **صوت مخصص من الهاتف**.
- معاينة الصوت قبل التشغيل، والتحكم بمستوى الصوت (**5% – 100%**)، وعدد مرات التكرار (**1 – 10**).

### 5. الموثوقية في الخلفية والتحديث
- خدمة أمامية لتشغيل الصوت (`FOREGROUND_SERVICE_MEDIA_PLAYBACK`) وجدولة منبهات دقيقة عبر `AlarmManager`.
- إعادة جدولة تلقائية بعد إعادة تشغيل الجهاز (`BootReceiver`) أو تغيير الوقت والمنطقة الزمنية (`TimeChangeReceiver`).
- بطاقة مدمجة لفحص صلاحيات الإشعارات، التنبيهات الدقيقة، وإعدادات البطارية.
- تحقق يدوي من التحديثات مع شريط تقدم وتثبيت ملف APK مباشرة من داخل التطبيق.

## الصلاحيات المطلوبة وتنبيهات الخلفية

يستخدم التطبيق الصلاحيات التالية:
- `POST_NOTIFICATIONS` — عرض إشعارات التنبيه.
- `SCHEDULE_EXACT_ALARM` — جدولة التنبيهات في وقتها الدقيق.
- `RECEIVE_BOOT_COMPLETED` — إعادة جدولة التذكير بعد إعادة تشغيل الهاتف.
- `FOREGROUND_SERVICE` و`FOREGROUND_SERVICE_MEDIA_PLAYBACK` و`WAKE_LOCK` — ضمان تشغيل صوت التنبيه عند إطفاء الشاشة.
- `INTERNET` و`REQUEST_INSTALL_PACKAGES` — التحقق من التحديثات وتثبيتها عند طلب المستخدم.

> **تنبيه مهم لأجهزة Android وSamsung**: لضمان دقة التنبيهات في الخلفية، يُنصح بتفعيل الإشعارات والتنبيهات الدقيقة وضبط خيار البطارية للتطبيق على **«غير مقيد»**. في حال استخدام **«إيقاف إجباري / Force Stop»** من إعدادات النظام، تتوقف جميع التنبيهات تلقائياً ويلزم فتح التطبيق وتشغيل التذكير يدوياً.

## هيكل المشروع

```text
ReminderIntervalApp/
├── .github/workflows/android-apk.yml   # بناء وتوقيع والتحقق من APK ونشر الإصدار
├── Models/SoundOption.cs               # قائمة الأصوات المدمجة والمخصصة
├── Services/
│   ├── AppUpdateService.cs             # التحقق اليدوي من التحديثات وتنزيل/تثبيت APK
│   ├── ReminderService.cs              # تنسيق الجدولة والتحكم بالتذكير
│   └── ReminderSettingsStore.cs        # تخزين الإعدادات وحساب أوقات العمل والتنبيه التالي
├── Platforms/Android/                  # مستقبلات المنبهات والإشعارات وخدمة الصوت
├── MainPage.xaml(.cs)                  # الواجهة الرئيسية (RTL)
└── ReminderIntervalApp.csproj          # إعدادات المشروع (.NET 10 / Android)
```

## البناء والتكامل المستمر (CI/CD)

ينشئ سير العمل [.github/workflows/android-apk.yml](.github/workflows/android-apk.yml) ملف APK موقّعاً تلقائياً عند الدفع إلى الفرعين `main` أو `development`، أو عند التشغيل اليدوي (`workflow_dispatch`)، ويتحقق من صحة التوقيع وبصمة SHA-256 للشهادة عبر `apksigner` قبل رفعه كـ Artifact أو نشره كإصدار.

### أسرار التوقيع المطلوبة في GitHub Secrets
- `ANDROID_KEYSTORE_BASE64`
- `ANDROID_KEYSTORE_PASSWORD`
- `ANDROID_KEY_ALIAS` (`reminderinterval`)
- `ANDROID_KEY_PASSWORD`

### البناء المحلي (يتطلب .NET 10 SDK و`maui-android`)

```bash
dotnet workload install maui-android
dotnet restore ReminderIntervalApp.csproj
dotnet publish ReminderIntervalApp.csproj -c Release -f net10.0-android -p:AndroidPackageFormat=apk
```
