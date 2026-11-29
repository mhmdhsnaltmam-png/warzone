# إصلاحات هذه النسخة + البناء عبر GitHub Actions

## الإصلاحات
1. `Packages/manifest.json`: إضافة وحدات Unity المدمجة (Physics, Audio, ParticleSystem...) — بدونها قد تُعطَّل وتفشل الترجمة.
2. `Fx.cs`: المؤثرات تستخدم `Sprites/Default` (شفاف ومضمّن دائماً)؛ شيدر URP للجسيمات معتم افتراضياً.
3. `WarZoneUrpSetup.cs`: إضافة الشيدرات المستخدمة عبر `Shader.Find` إلى Always Included Shaders، وإلا تُحذف من APK وتظهر الأجسام وردية/بلا إضاءة. مع مسار بديل لإنشاء Renderer.
4. `BuildScript.cs` (جديد): بناء APK من سطر الأوامر ويهيّئ URP بشكل متزامن (delayCall غير موثوق في batchmode).
5. `GameBootstrap.cs`: خلفية كاميرا لونية (لا يوجد Skybox).
6. `ExplosiveBarrel.cs`: `bounds.ClosestPoint` بدل `collider.ClosestPoint` (غير مدعوم مع CharacterController).
7. `Target.cs`: حماية من null في المادة.
8. `ProjectVersion.txt` → 2022.3.62f1 (يدعم Android API 35)، وTarget SDK = Auto.
9. `.github/workflows/build-android.yml` + `.gitignore` للـ APK.

## البناء
Unity لا يعمل على Termux. استخدم Termux فقط لـ `git push`، والبناء يتم على سيرفر GitHub.
أضف في Settings → Secrets → Actions: `UNITY_LICENSE` و`UNITY_EMAIL` و`UNITY_PASSWORD`
(طريقة الترخيص الشخصي: https://game.ci/docs/github/activation).
ثم Actions → Build Android APK → Run workflow → حمّل `WarZone-APK` من Artifacts.
