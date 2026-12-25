using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace WarZone
{
    /// نظام الأسلحة: إطلاق (Hitscan)، انتشار، ارتداد، إعادة تلقيم، تبديل، تصويب
    [DefaultExecutionOrder(100)]
    public class WeaponSystem : MonoBehaviour
    {
        public class Slot { public WeaponStats s; public int mag, reserve; public GameObject model; public Transform muzzle; public bool imported; }

        public Slot[] slots;
        public int index = -1;
        public static System.Action<Vector3, Vector3, string> NetShot;
        public static System.Action<ulong, float> NetHit;
        public Slot Current => slots != null && index >= 0 && index < slots.Length ? slots[index] : null;
        public bool Reloading { get; private set; }
        public bool Aiming { get; private set; }
        public event Action Changed;
        internal event Action AmmoSpent;
        public event Action<bool> HitMarker;   // true = قتل

        const int IgnoreMask = ~(1 << 2);
        PlayerController player; CameraRig rig; SoldierModel soldier; Transform holder, modelRoot;
        bool fireHeld; float pendingUntil, nextFire, bloom, kick, reloadT, switchAnim;
        Transform handAnchor;
        bool weaponAnchorDiagnosticLogged;
        int diagOutfit = -1;
        ErrorOverlay diagnostics;
        internal void BindDiagnostics(ErrorOverlay overlay) => diagnostics = overlay;
        internal void RequestWeaponInfo() => weaponAnchorDiagnosticLogged = false;
        bool usedArmRig;
        float loweredBlend;
        bool wasFirstPerson;
        GameObject diagModel;
        // Reused explosion query storage avoids a fresh collider array and HashSet per blast.
        readonly Collider[] explosionHits = new Collider[128];
        readonly System.Collections.Generic.HashSet<Health> explosionSeen =
            new System.Collections.Generic.HashSet<Health>();
        Vector3 fpsOffset = new Vector3(.22f, -.22f, .45f);

        public void Init(PlayerController p, CameraRig r)
        {
            player = p; rig = r;
            soldier = p != null ? p.GetComponentInChildren<SoldierModel>(true) : null;
            handAnchor = soldier != null ? soldier.WeaponAnchor : null;
            holder = new GameObject("WeaponHolder").transform;
            modelRoot = new GameObject("Model").transform; modelRoot.SetParent(holder, false);
            var all = WeaponStats.CreateAll();
            slots = new Slot[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                WeaponProgression.Apply(all[i]);
                if (all[i].PrivateRifle) Sfx.Get(all[i].sound);
                var sl = new Slot { s = all[i], mag = all[i].mag, reserve = all[i].reserve };
                if (all[i].series >= 0) { slots[i] = sl; continue; }
                sl.model = BuildModel(all[i], out sl.muzzle);
                sl.imported = sl.model.GetComponent<GunFlip>() != null;
                sl.model.transform.SetParent(modelRoot, false);
                sl.model.SetActive(false);
                slots[i] = sl;
            }
            Select(0);
        }

        int ownedMask = -1;
        int chosenSeries = -1;
        internal bool ArsenalUnlocked { get; private set; }
        internal void UnlockArsenal() => ArsenalUnlocked = true;

        internal bool EquipSeries(int n, int sight)
        {
            if (!ArsenalUnlocked || !Arsenal.Valid(n, sight) || Reloading || Striking || slots == null) return false;
            int target = Arsenal.First + n;
            var slot = slots[target];
            var stats = Arsenal.Create(n, sight);
            WeaponProgression.Apply(stats);
            var model = Arsenal.Build(stats, out var muzzle);
            if (!model) return false;
            if (scopeHidden) RestoreScopeView();
            if (slot.model)
            {
                slot.model.SetActive(false);
                Destroy(slot.model);
            }
            slot.model = model;
            slot.imported = true;
            slot.muzzle = muzzle;
            slot.s = stats;
            model.transform.SetParent(modelRoot, false);
            if (chosenSeries >= 0 && chosenSeries != target && chosenSeries != index &&
                slots[chosenSeries] != carried && slots[chosenSeries].model)
            {
                Destroy(slots[chosenSeries].model);
                slots[chosenSeries].model = null;
                slots[chosenSeries].muzzle = null;
            }
            chosenSeries = target;
            if (index != target) Select(target);
            else
            {
                SetAim(false);
                Changed?.Invoke();
            }
            return index == target;
        }

        internal bool RiflesUnlocked { get; private set; }
        internal bool Available(int i)
        {
            if (slots == null || i < 0 || i >= slots.Length || slots[i]?.s == null) return false;
            if (slots[i].s.series >= 0) return ArsenalUnlocked && i == chosenSeries && slots[i].model != null;
            if (slots[i].s.PrivateRifle) return RiflesUnlocked && slots[i].imported;
            return (ownedMask & (1 << i)) != 0;
        }

        internal void UnlockRifles()
        {
            RiflesUnlocked = true;
            Changed?.Invoke();
        }

        internal void SetLootMode(bool limited)
        {
            if (limited) { RiflesUnlocked = false; ArsenalUnlocked = false; chosenSeries = -1; }
            if (!limited) { ownedMask = -1; Changed?.Invoke(); return; }
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i]?.s?.id != "pistol" || slots[i].model == null) continue;
                ownedMask = 1 << i;
                Select(i);
                if (carried != null && carried.model != null)
                {
                    carried.model.SetActive(false);
                    carried.model.transform.SetParent(modelRoot, false);
                }
                carried = null;
                if (sling != null) sling.gameObject.SetActive(false);
                Changed?.Invoke();
                return;
            }
        }

        public void ResetAmmo()
        {
            if (slots == null) return;
            foreach (var s in slots)
            {
                if (s == null || s.s == null) continue;
                s.mag = s.s.mag; s.reserve = s.s.reserve;
            }
            fireHeld = false;
            strikeUntil = pendingUntil = nextFire = reloadT = bloom = kick = 0f;
            SetAim(false);
            Reloading = false; StopAllCoroutines(); Changed?.Invoke();
        }

        /// سلاح من صندوق: يُجهَّز باليد بمخزن ممتلئ وذخيرة إضافية. يعيد اسم السلاح.
        public string TakeFromCrate(string id)
        {
            if (slots == null) return null;
            for (int i = 0; i < slots.Length; i++)
            {
                var sl = slots[i];
                if (sl == null || sl.s == null || sl.s.series >= 0 || sl.s.PrivateRifle || sl.s.id != id || sl.model == null) continue;
                StopAllCoroutines(); Reloading = false;
                ownedMask |= 1 << i;
                sl.mag = sl.s.mag; sl.reserve = sl.s.reserve + sl.s.mag * 2;
                if (index == i) { reloadT = 0f; Changed?.Invoke(); }
                else Select(i);
                return sl.s.nameAr;
            }
            return null;
        }

        // ---------- أوامر الإدخال ----------
        internal void ShowHolder(bool visible) { if (holder != null) holder.gameObject.SetActive(visible); }
        public void PressFire(bool down) { fireHeld = down; if (down) pendingUntil = Time.time + .25f; }
        public void SetAim(bool a)
        {
            if (a && Current != null && Arsenal.Blade(Current.s.series)) return;
            if (a && player != null && player.OnTransport) return;
            Aiming = a;
            var stats = Current != null ? Current.s : null;
            if (rig != null) rig.SetAim(a, stats != null ? stats.adsFov : 60f, stats != null ? stats.optic : Optic.Iron);
            if (player != null) player.speedMultiplier = a ? .6f : 1f;
        }

        public int UpgradeCurrent()
        {
            if (Current == null || Current.s == null) return 0;
            if (Reloading) return WeaponProgression.GetLevel(Current.s.id);

            string weaponId = Current.s.id;
            int oldLevel = WeaponProgression.GetLevel(weaponId);
            if (oldLevel >= WeaponProgression.MaxLevel) return oldLevel;

            var baseStats = WeaponStats.CreateAll();
            WeaponStats nextStats = null;

            for (int i = 0; i < baseStats.Length; i++)
            {
                if (baseStats[i].id == weaponId)
                {
                    nextStats = baseStats[i];
                    break;
                }
            }

            if (nextStats == null) return oldLevel;
            if (Current.s.series >= 0)
            {
                nextStats = Arsenal.Create(Current.s.series, Current.s.sight);
                nextStats.sightHeight = Current.s.sightHeight;
            }

            int oldMagCapacity = Current.s.mag;
            int oldReserveCapacity = Current.s.reserve;
            int oldMag = Current.mag;
            int oldReserve = Current.reserve;

            int level = WeaponProgression.Upgrade(weaponId);
            if (level == oldLevel) return level;

            WeaponProgression.Apply(nextStats);

            int newMagCapacity = nextStats.mag;
            int newReserveCapacity = nextStats.reserve;

            Current.s = nextStats;
            Current.mag = Mathf.Clamp(
                oldMag + (newMagCapacity - oldMagCapacity),
                0, newMagCapacity);
            Current.reserve = Mathf.Max(
                0, oldReserve + (newReserveCapacity - oldReserveCapacity));

            if (Aiming && rig != null)
                rig.SetAim(true, Current.s.adsFov, Current.s.optic);

            Changed?.Invoke();
            return level;
        }
        public void ToggleAim() => SetAim(!Aiming);
        public void Next()
        {
            if (slots == null) return;
            for (int step = 1; step < slots.Length; step++)
            {
                int next = (index + step) % slots.Length;
                if (Available(next)) { Select(next); return; }
            }
        }

        Transform sling;
        Slot carried;
        /// السلاح المحمول على الظهر (-1 لا يوجد)، ليراه الآخرون.
        public int CarriedIndex => slots == null || carried == null ? -1 : System.Array.IndexOf(slots, carried);
        void StowPrevious()
        {
            if (carried != null && carried.model != null)
            {
                carried.model.SetActive(false);
                if (carried.s.series >= 0 && carried.s.series + Arsenal.First != chosenSeries)
                {
                    Destroy(carried.model);
                    carried.model = null;
                    carried.muzzle = null;
                }
                else carried.model.transform.SetParent(modelRoot, false);
            }
            carried = Current;
            if (carried == null || carried.model == null) return;
            if (sling == null)
            {
                sling = new GameObject("BackWeapon").transform;
                sling.SetParent(player.transform, false);
                sling.gameObject.SetActive(false);
            }
            carried.model.transform.SetParent(sling, false);
        }

        void UpdateSling()
        {
            if (sling == null) return;
            bool show = !rig.firstPerson && !scopeHidden && soldier != null &&
                soldier.BodyVisible && soldier.isActiveAndEnabled && player.isActiveAndEnabled;
            if (sling.gameObject.activeSelf != show) sling.gameObject.SetActive(show);
            if (!show) return;
            Transform bone = soldier.CarryBone;
            Transform body = player.transform;
            Vector3 pivot = bone != null ? bone.position : body.position + Vector3.up * (player.EyeHeight - .35f);
            Vector3 up = bone != null && soldier.CarryHips != null ? (bone.position - soldier.CarryHips.position).normalized : body.up;
            if (up.sqrMagnitude < .1f) up = body.up;
            Vector3 right = body.right;
            Vector3 forward = Vector3.Cross(right, up).normalized;
            if (forward.sqrMagnitude < .1f) forward = body.forward;
            bool packed = BackPack.Selected >= 0;   // مع الحقيبة يُحمل السلاح خلفها لا داخلها
            sling.localScale = Vector3.one * .72f;   // السلاح على الظهر أصغر حتى لا يبدو ضخماً
            sling.SetPositionAndRotation(pivot - forward * (SoldierModel.SlingDepth(soldier.CurrentOutfit) + (packed ? .17f : 0f)) - up * (packed ? .02f : .18f) + right * (packed ? .06f : .10f),
                Quaternion.LookRotation(up - right * .48f, -forward));
        }

        public void Select(int i)
        {
            if (!Available(i) || i == index) return;
            if (slots[i] == null || slots[i].s == null || slots[i].model == null) return;
            StopAllCoroutines(); Reloading = false; reloadT = 0;
            if (scopeHidden) RestoreScopeView();
            StowPrevious();
            if (Aiming && Arsenal.Blade(slots[i].s.series)) SetAim(false);
            index = i; slots[i].model.SetActive(true); switchAnim = 1f; pendingUntil = 0;
            if (rig != null) rig.SetAim(Aiming, Current.s.adsFov, Current.s.optic);
            Sfx.Play2D("bolt", .5f);
            Changed?.Invoke();
        }

        float strikeUntil;
        internal float AimPitch => rig != null ? rig.pitch : 0f;
        internal bool JumpParity => soldier != null && soldier.JumpParity;
        internal bool HitParity => soldier != null && soldier.HitParity;
        internal int Outfit => soldier != null ? soldier.CurrentOutfit : 0;
        internal bool Striking => Time.time < strikeUntil;

        public void Melee()
        {
            if (!isActiveAndEnabled || Reloading || Time.time < nextFire || Time.timeScale <= 0f ||
                player == null || !player.isActiveAndEnabled || rig == null || rig.cam == null) return;
            PressFire(false);
            pendingUntil = 0;
            SetAim(false);
            player.sprinting = false;
            nextFire = Time.time + .68f;
            strikeUntil = Time.time + .38f;
            var eye = player.transform.position + Vector3.up * (player.EyeHeight - .12f);
            var camera = rig.cam.transform;
            Vector3 point = camera.position + camera.forward * 8f;
            if (Physics.Raycast(camera.position, camera.forward, out var aimHit, 12f, IgnoreMask,
                QueryTriggerInteraction.Ignore)) point = aimHit.point;
            var forward = (point - eye).normalized;
            if (Vector3.Dot(forward, camera.forward) < .2f ||
                !Physics.SphereCast(eye, .14f, forward, out var hit, 1.65f, IgnoreMask,
                    QueryTriggerInteraction.Ignore)) return;
            var victim = hit.collider.GetComponentInParent<Health>();
            if (victim == null || victim.IsDead || victim.gameObject == player.gameObject)
            {
                Fx.Impact(hit.point, hit.normal, false);
                return;
            }
            float strikeDamage = Current != null && Arsenal.Blade(Current.s.series) ? Current.s.damage : 45f;
            var remote = hit.collider.GetComponentInParent<Net.RemotePlayer>();
            if (remote != null)
            {
                if (!remote.Alive) return;
                NetHit?.Invoke(remote.ClientId, strikeDamage);
            }
            else victim.Damage(strikeDamage, gameObject);
            Fx.Impact(hit.point, hit.normal, true);
            HitMarker?.Invoke(victim.IsDead);
            Sfx.Play2D("hit", .5f);
        }

        public void Reload()
        {
            var c = Current;
            if (c == null || Striking || Reloading || c.mag >= c.s.mag || c.reserve <= 0) return;
            StartCoroutine(ReloadRoutine(c));
        }

        IEnumerator ReloadRoutine(Slot c)
        {
            Reloading = true; reloadT = 0; Changed?.Invoke();
            Sfx.Play2D("mag_out", .6f);
            bool inPlayed = false;
            for (float t = 0; t < c.s.reloadTime; t += Time.deltaTime)
            {
                reloadT = t / c.s.reloadTime;
                if (!inPlayed && reloadT > .6f) { Sfx.Play2D("mag_in", .7f); inPlayed = true; }
                yield return null;
            }
            int take = Mathf.Min(c.s.mag - c.mag, c.reserve);
            c.mag += take; c.reserve -= take;
            Reloading = false; reloadT = 0; Changed?.Invoke();
        }

        // ---------- الإطلاق ----------
        void Update()
        {
            float dt = Time.deltaTime;
            bloom = Mathf.MoveTowards(bloom, 0, dt * 5f);
            kick = Mathf.MoveTowards(kick, 0, dt * 7f);
            switchAnim = Mathf.MoveTowards(switchAnim, 0, dt * 3.5f);
        }

        void DispatchShot()
        {
            if (player.OnTransport) return;
            var c = Current;
            if (c == null || c.s == null || Reloading) return;
            bool want = c.s.auto ? fireHeld : Time.time < pendingUntil;
            if (want && Arsenal.Blade(c.s.series)) { Melee(); return; }
            if (want && Time.time >= nextFire && Fire(c) && !c.s.auto) pendingUntil = 0;
        }

        public float ComputeSpread()
        {
            var c = Current; if (c == null) return 0f;
            float b = Aiming ? c.s.spreadAds : c.s.spreadHip, m = 1f;
            if (!player.Grounded) m = 2.5f; else if (player.IsMoving) m = player.sprinting ? 1.8f : 1.4f;
            if (player.stance == Stance.Crouch) m *= .8f; else if (player.stance == Stance.Prone) m *= .6f;
            return b * m + bloom * (Aiming ? .38f : 1f);
        }

        /// مساعدة تصويب خفيفة على شاشات اللمس: تسحب الطلقة نحو أقرب عدو مرئي قريب من المؤشر
        Vector3? FindAssist(Transform ct, float range, float maxAngle)
        {
            Vector3? best = null;
            float bestDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            float rangeSq = range * range;
            Vector3 origin = ct.position;
            Vector3 forward = ct.forward;
            for (int i = 0; i < EnemyAI.All.Count; i++)
            {
                var e = EnemyAI.All[i];
                if (e == null || e.IsDead) continue;
                Vector3 chest = e.transform.position + Vector3.up * 1.25f;
                Vector3 to = chest - origin;
                float distSq = to.sqrMagnitude;
                if (distSq > rangeSq || distSq < 1f) continue;

                // Compare cosine values instead of Vector3.Angle (which performs acos).
                float invDist = 1f / Mathf.Sqrt(distSq);
                float aimDot = Vector3.Dot(forward, to) * invDist;
                if (aimDot <= bestDot) continue;
                if (Physics.Linecast(origin, chest, out RaycastHit h, IgnoreMask, QueryTriggerInteraction.Ignore))
                {
                    Transform hitTransform = h.collider != null ? h.collider.transform : null;
                    // The enemy transform is already known; avoid a component-hierarchy lookup
                    // for every candidate during touch aim-assist scans.
                    if (hitTransform != e.transform &&
                        (hitTransform == null || !hitTransform.IsChildOf(e.transform))) continue;
                }
                bestDot = aimDot;
                best = to * invDist;
            }
            return best;
        }

        bool TraceShot(Vector3 cameraPos, Vector3 direction, float range, out RaycastHit hit)
        {
            bool found = Physics.Raycast(cameraPos,direction,out hit,range,IgnoreMask,QueryTriggerInteraction.Ignore);
            if (rig.firstPerson) return found;
            // A shoulder camera can peek past a doorway while the player is behind it.
            Vector3 eye=player.transform.position+Vector3.up*player.EyeHeight;
            Vector3 target=found ? hit.point : cameraPos+direction*range;
            if (Physics.Linecast(eye,target,out var block,IgnoreMask,QueryTriggerInteraction.Ignore)
                && (!found || block.collider!=hit.collider))
            {
                hit=block;
                return true;
            }
            return found;
        }

        bool Fire(Slot c)
        {
            // Guard incomplete slots/camera references instead of crashing the combat loop.
            if (c == null || c.s == null || c.muzzle == null ||
                player == null || rig == null || rig.cam == null)
                return false;
            if (c.mag <= 0)
            {
                nextFire = Time.time + .3f; Sfx.Play2D("empty", .7f);
                if (c.reserve > 0) Reload();
                return false;
            }
            c.mag--; nextFire = Time.time + 1f / c.s.fireRate; player.sprinting = false;
            var s = c.s; var ct = rig.cam.transform;
            float spread = ComputeSpread(); bool anyHit = false, kill = false;
            Vector3 mp = c.muzzle.position;
            int tracerLimit = Application.isMobilePlatform ? 1 : 3;

            Vector3 aim = ct.forward;
            // إذا كان المؤشر على عدو حي فلا نسحب الطلقة نحو الصدر
            bool onTarget = false;
            if (Physics.Raycast(ct.position, ct.forward, out var look, s.range, IgnoreMask, QueryTriggerInteraction.Ignore))
            {
                var enemy = look.collider.GetComponentInParent<EnemyAI>();
                onTarget = enemy != null && !enemy.IsDead;
            }
            if (onTarget) spread *= .5f;
            else
            {
                Vector3? assist = Aiming ? (Vector3?)null : FindAssist(ct, s.range, 2f);
                if (assist.HasValue) { aim = Vector3.Slerp(ct.forward, assist.Value, .35f); spread *= .5f; }
            }

            Vector3 firstEnd = ct.position + ct.forward * s.range;
            for (int p = 0; p < s.pellets; p++)
            {
                Vector3 dir = Quaternion.AngleAxis(Random.value * 360f, aim) *
                              (Quaternion.AngleAxis(Random.Range(0f, spread), Vector3.Cross(aim, Vector3.up).normalized) * aim);
                Vector3 end;
                if (TraceShot(ct.position, dir, s.range, out var hit))
                {
                    end = hit.point;
                    if (s.blast > 0f)
                    {
                        Explode(hit.point + hit.normal * .2f, s, ref anyHit, ref kill);
                        Fx.Tracer(mp, end);
                        continue;
                    }
                    float dmg = s.damage * Mathf.Lerp(1f, .5f, hit.distance / s.range);
                    var remote = hit.collider.GetComponentInParent<WarZone.Net.RemotePlayer>();
                    if (remote != null && remote.Alive)
                    {
                        if (p == 0) firstEnd = end;
                        NetHit?.Invoke(remote.ClientId, dmg);
                        anyHit = true;
                        Fx.Impact(hit.point, hit.normal, true);
                        if (p < tracerLimit) Fx.Tracer(mp, end);
                        continue;
                    }
                    var h = hit.collider.GetComponentInParent<Health>();
                    if (h != null && !h.IsDead)
                    {
                        if (hit.collider.name == "Head" || HitHead(ct.position, dir, hit)) dmg *= 2f;
                        h.Damage(dmg, gameObject);
                        anyHit = true; kill |= h.IsDead;
                        Fx.Impact(hit.point, hit.normal, true);
                    }
                    else Fx.Impact(hit.point, hit.normal, false);
                }
                else end = ct.position + dir * s.range;
                if (p == 0) firstEnd = end;
                if (p < tracerLimit) Fx.Tracer(mp, end);
            }

            if (soldier != null) soldier.PlayFireAnimation();
            if (s.series != 24) Fx.Muzzle(c.muzzle);
            EnemyAI.NotifyGunshot(mp, s.cls == WeaponClass.Pistol ? 45f : 90f);
            Sfx.Play(s.sound, mp, 1f, Random.Range(.96f, 1.04f));
            NetShot?.Invoke(mp, firstEnd, s.sound);
            float am = Aiming ? .7f : 1f;
            rig.AddRecoil(s.recoilUp * am * Random.Range(.85f, 1.15f), Random.Range(-s.recoilSide, s.recoilSide) * am);
            bloom = Mathf.Min(bloom + s.spreadHip * .12f, s.spreadHip * .8f);
            kick = 1f;
            CameraRig.Shake(Mathf.Clamp(s.recoilUp * .12f, .03f, .5f));
            if (anyHit) { HitMarker?.Invoke(kill); Sfx.Play2D("hit", .5f); }
            AmmoSpent?.Invoke();
            if (c.mag == 0 && c.reserve > 0) Reload();
            return true;
        }

        // كبسولة حركة العدو (CharacterController) تلتقط الرصاصة قبل كرة الرأس؛
        // نفحص ما بداخلها لنعرف إن كانت الرصاصة مرت عبر الرأس فعلاً.
        static readonly RaycastHit[] headHits = new RaycastHit[8];
        bool HitHead(Vector3 origin, Vector3 dir, RaycastHit first)
        {
            if (!(first.collider is CharacterController)) return false;
            int n = Physics.RaycastNonAlloc(origin, dir, headHits, first.distance + 1.2f,
                                            IgnoreMask, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++)
            {
                Collider c = headHits[k].collider;
                if (c != null && c.name == "Head" && c.transform.IsChildOf(first.collider.transform))
                    return true;
            }
            return false;
        }

        static readonly WeaponStats ThrowableStats = new WeaponStats { damage = 105f, blast = 5f };

        internal void DetonateThrowable(Vector3 pos)
        {
            bool hit = false, killed = false;
            Explode(pos, ThrowableStats, ref hit, ref killed);
            if (hit) HitMarker?.Invoke(killed);
        }

        void Explode(Vector3 pos, WeaponStats s, ref bool anyHit, ref bool kill)
        {
            Fx.Explosion(pos, s.blast);
            Net.NetWorldSync.Explosion(pos, s.blast);
            Sfx.Play("explosion", pos, 1f, 1f, .9f);
            explosionSeen.Clear();
            int count = Physics.OverlapSphereNonAlloc(pos, s.blast, explosionHits, ~0,
                QueryTriggerInteraction.UseGlobal);
            for (int i = 0; i < count; i++)
                ApplyExplosionDamage(explosionHits[i], pos, s, ref anyHit, ref kill);

            // Preserve correctness in unusually dense scenes instead of silently truncating at buffer capacity.
            if (count == explosionHits.Length)
                foreach (var col in Physics.OverlapSphere(pos, s.blast, ~0, QueryTriggerInteraction.UseGlobal))
                    ApplyExplosionDamage(col, pos, s, ref anyHit, ref kill);
        }

        void ApplyExplosionDamage(Collider col, Vector3 pos, WeaponStats s, ref bool anyHit, ref bool kill)
        {
            if (col == null) return;
            var h = col.GetComponentInParent<Health>();
            if (h == null || h.IsDead || !explosionSeen.Add(h)) return;
            float d = Vector3.Distance(pos, col.bounds.ClosestPoint(pos));
            float damage = s.damage * (1f - Mathf.Clamp01(d / s.blast));
            var remote = s.series == 13 ? col.GetComponentInParent<Net.RemotePlayer>() : null;
            if (remote != null)
            {
                if (remote.Alive && damage > 0f) { NetHit?.Invoke(remote.ClientId, damage); anyHit = true; }
                return;
            }
            h.Damage(damage, gameObject);
            if (h.gameObject == player.gameObject) return;
            anyHit = true;
            kill |= h.IsDead;
        }

        // ---------- رؤية المنظار المكبّر ----------
        // عند التصويب بمنظار ACOG/قناص نُخفي الجندي والسلاح حتى لا يحجبا الصورة داخل المنظار.
        bool scopeHidden;
        GameObject scopeModel;
        readonly System.Collections.Generic.List<Renderer> scopeHiddenRenderers =
            new System.Collections.Generic.List<Renderer>();

        void OnDisable()
        {
            if (scopeHidden) RestoreScopeView();
            if (sling != null) sling.gameObject.SetActive(false);
            fireHeld = false;
            pendingUntil = 0f;
        }

        void UpdateScopeView()
        {
            bool want = false;
            if (Aiming && Current != null && rig != null && rig.cam != null &&
                (Current.s.optic == Optic.Acog || Current.s.optic == Optic.Scope8))
            {
                float t = rig.AdsProgress;
                want = t > .55f;
            }
            if (scopeHidden && (!want || (Current != null && Current.model != scopeModel)))
                RestoreScopeView();
            if (want && !scopeHidden) HideForScope();
        }

        readonly System.Collections.Generic.List<Renderer> scopeScratch = new System.Collections.Generic.List<Renderer>(32);
        void HideForScope()
        {
            scopeHidden = true;
            scopeModel = Current.model;
            scopeHiddenRenderers.Clear();
            if (holder != null)
            {
                var rs = scopeScratch;
                rs.Clear();
                holder.GetComponentsInChildren<Renderer>(false,rs);
                // M4 الثلجية/النارية: يبقى السلاح ظاهراً ويُخفى مجسم السكوب فقط (الإطار الخلفي يرسمه ScopeOverlay).
                bool keepGun = Current.s.id == "m4_ice" || Current.s.id == "m4_fire";
                // منظور ثالث: مجسم السكوب الحقيقي يبقى ظاهراً والكاميرا تنظر من خلف نافذته (انظر AlignCameraToSight).
                if (keepGun && rig != null && !rig.firstPerson) return;
                for (int i = 0; i < rs.Count; i++)
                {
                    if (rs[i] == null || !rs[i].enabled) continue;
                    if (keepGun && !IsUnderSight(rs[i].transform)) continue;
                    rs[i].enabled = false; scopeHiddenRenderers.Add(rs[i]);
                }
                if (keepGun) return;
            }
            if (rig.body != null && !rig.firstPerson) rig.body.SetVisible(false);
        }

        // ---------- تصويب M4 عبر السكوب الحقيقي ----------
        // الكاميرا تتحرك إلى خلف نافذة مجسم السكوب على محور السلاح، فيبقى السكوب جزءاً من السلاح
        // (يتحرك مع الارتداد والاهتزاز) بدل إطار مسطح على الشاشة.
        float sightBlend;
        GameObject sightCacheFor;
        readonly System.Collections.Generic.List<MeshFilter> sightFilters = new System.Collections.Generic.List<MeshFilter>(4);
        static readonly Vector3[] boxCorners = new Vector3[8];

        void CacheSightFilters()
        {
            sightCacheFor = Current != null ? Current.model : null;
            sightFilters.Clear();
            if (sightCacheFor == null) return;
            var all = sightCacheFor.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].sharedMesh != null && IsUnderSight(all[i].transform)) sightFilters.Add(all[i]);
        }

        void AlignCameraToSight(float dt)
        {
            bool eligible = Current != null && rig != null && !rig.firstPerson && Aiming &&
                            (Current.s.id == "m4_ice" || Current.s.id == "m4_fire");
            sightBlend = Mathf.MoveTowards(sightBlend, eligible ? 1f : 0f, dt * 7f);
            if (sightBlend <= 0f || holder == null) return;
            if (sightCacheFor != Current.model) CacheSightFilters();
            if (sightFilters.Count == 0) return;

            // أبعاد السكوب في إحداثيات السلاح العالمية: يمين/أعلى/أمام.
            Vector3 o = holder.position, rt = holder.right, up = holder.up, fw = holder.forward;
            float xmin = 1e9f, xmax = -1e9f, ymin = 1e9f, ymax = -1e9f, zmin = 1e9f;
            for (int i = 0; i < sightFilters.Count; i++)
            {
                var mf = sightFilters[i];
                if (mf == null) continue;
                Bounds b = mf.sharedMesh.bounds;
                int n = 0;
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        for (int z = -1; z <= 1; z += 2)
                            boxCorners[n++] = mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z)));
                for (int k = 0; k < 8; k++)
                {
                    Vector3 d = boxCorners[k] - o;
                    float px = Vector3.Dot(d, rt), py = Vector3.Dot(d, up), pz = Vector3.Dot(d, fw);
                    if (px < xmin) xmin = px; if (px > xmax) xmax = px;
                    if (py < ymin) ymin = py; if (py > ymax) ymax = py;
                    if (pz < zmin) zmin = pz;
                }
            }
            float h = ymax - ymin;
            if (h < .005f) return;
            // مركز النافذة ≈ 71.5% من ارتفاع الوجه الخلفي، وارتفاعها ≈ 32% منه.
            float winH = .324f * h;
            // نافذة السكوب تشغل ≈11% من ارتفاع الشاشة (السكوب ≈ثلث الشاشة) فيبقى السلاح ظاهراً.
            float fov = Mathf.Max(20f, Current.s.adsFov);
            float dist = winH / .11f / (2f * Mathf.Tan(fov * .5f * Mathf.Deg2Rad));
            Vector3 eye = o + rt * ((xmin + xmax) * .5f) + up * (ymin + .715f * h) + fw * (zmin - dist);
            float k01 = sightBlend * sightBlend * (3f - 2f * sightBlend);
            var ct2 = rig.cam.transform;
            ct2.position = Vector3.Lerp(ct2.position, eye, k01);
        }

        static bool IsUnderSight(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name == "Sight") return true;
            return false;
        }

        void RestoreScopeView()
        {
            scopeHidden = false;
            scopeModel = null;
            for (int i = 0; i < scopeHiddenRenderers.Count; i++)
                if (scopeHiddenRenderers[i] != null) scopeHiddenRenderers[i].enabled = true;
            scopeHiddenRenderers.Clear();
            if (rig != null && rig.body != null) rig.body.SetVisible(!rig.firstPerson);
        }

        // ---------- عرض السلاح ----------
        void LateUpdate()
        {
            if (Current == null || player == null || rig == null || rig.cam == null ||
                holder == null || modelRoot == null) return;
            float dt = Time.deltaTime; var ct = rig.cam.transform;
            UpdateScopeView();
            UpdateSling();
            usedArmRig = false;
            float gesture = GameUI.Instance ? GameUI.Instance.CastProgress : -1f;
            if (gesture >= 0f)
            {
                pendingUntil=0;
                fireHeld=false;
                holder.SetPositionAndRotation(ct.position - ct.up * 2f - ct.forward, ct.rotation);
                if (soldier)
                {
                    soldier.ApplyAimPose(rig.pitch,1);
                    soldier.CastGesture(ct.rotation,gesture,GameUI.Instance.CastingSkill);
                }
                return;
            }
            DispatchShot();
            if (rig.firstPerson)
            {
                var stats = Current.s;
                bool kit = Arsenal.Mountable(stats.series);
                bool reflex = kit && stats.sight >= 0 && Arsenal.Zoom(stats.sight) == 1;
                float depth = reflex ? Arsenal.ReflexDepth(stats.series) : .4f;
                Vector3 hip = kit ? new Vector3(.175f, -.162f, .35f) : new Vector3(.22f, -.22f, .45f);
                Vector3 target = Aiming ? new Vector3(0, -Arsenal.SightHeight(stats), depth) : hip;
                float speed = reflex && Aiming ? 28f : 14f;
                fpsOffset = Vector3.Lerp(fpsOffset, target, 1f - Mathf.Exp(-speed * dt));
                Quaternion pose = ct.rotation;
                if (kit)
                {
                    float side = Mathf.Clamp01(fpsOffset.x / hip.x);
                    pose *= Quaternion.Euler(-3f * side, -6f * side, 0);
                }
                holder.SetPositionAndRotation(ct.TransformPoint(fpsOffset), pose);
            }
            else
            {
                // حدّث مرجع اليد عند تبديل الزي/الشخصية أثناء اللعب.
                handAnchor = soldier != null ? soldier.WeaponAnchor : null;
                Quaternion r = Quaternion.Euler(rig.pitch, rig.yaw, 0);
                if (soldier != null && soldier.HasArmRig)
                {
                    // وضعية حمل احترافية: السلاح عند الكتف باتجاه التصويب، واليدان تمسكانه بـ IK.
                    float lower = player.sprinting && !Aiming && !fireHeld ? 1f : 0f;
                    loweredBlend = Mathf.MoveTowards(loweredBlend, lower, dt * 4f);
                    soldier.ApplyAimPose(rig.pitch, 1f - loweredBlend * .6f);
                    Quaternion gunRot = r * Quaternion.Euler(loweredBlend * 14f, loweredBlend * -8f, 0f);
                    float z0 = Current.s.stockLen > .01f ? .08f + Current.s.stockLen : .36f;
                    Vector3 origin = soldier.RightShoulderPosition + gunRot * new Vector3(-.035f, .02f, z0);
                    origin += Vector3.up * (.14f * soldier.ProneBlend);
                    holder.SetPositionAndRotation(origin, gunRot);
                    usedArmRig = true;
                }
                else if (handAnchor != null)
                {
                    // Align the weapon grip with the palm instead of placing its origin inside the hand.
                    float gripZ = Mathf.Clamp(Current.s.bodyLen * .3f, .05f, .16f);
                    Vector3 gripOffset = new Vector3(0f, .12f, -gripZ);
                    Vector3 weaponPosition = handAnchor.position +
                        r * gripOffset;
                    holder.SetPositionAndRotation(weaponPosition, r);
                }
                else
                    holder.SetPositionAndRotation(player.transform.position + Vector3.up * (player.EyeHeight - .3f) + r * new Vector3(.3f, 0, .4f), r);
            }
            float rl = Reloading ? Mathf.Sin(reloadT * Mathf.PI) : 0f;
            float strike = Striking ? Mathf.Sin(Mathf.PI * (strikeUntil - Time.time) / .38f) : 0f;
            float visualKick = kick * Current.s.VisualKick;
            // The camera already kicks. Keep the reflex lens in front of the near plane.
            if (rig.firstPerson && Aiming && Current.s.series >= 0 && Current.s.sight >= 0 &&
                Arsenal.Zoom(Current.s.sight) == 1) visualKick *= .24f;
            modelRoot.localPosition = new Vector3(-strike * .09f, -rl * .12f - switchAnim * .25f, strike * .23f - visualKick * .05f);
            modelRoot.localRotation = Quaternion.Euler(rl * 40f + switchAnim * 50f - visualKick * 3f, -strike * 24f, strike * 16f);

            if (usedArmRig && soldier != null)
            {
                float gz = Mathf.Clamp(Current.s.bodyLen * .3f, .05f, .16f);
                Vector3 rightLocal = new Vector3(0f, -.12f, gz);
                Vector3 leftLocal = Current.s.stockLen > .01f
                    ? new Vector3(0f, -.075f, Current.s.bodyLen * .9f + Current.s.barrelLen * .22f)
                    : new Vector3(-.02f, -.13f, gz);
                if (Current.s.hasGrip && Current.imported)
                {
                    // مواضع محسوبة من شكل النموذج الحقيقي لكل سلاح.
                    rightLocal = Current.s.gripR;
                    leftLocal = Current.s.gripL;
                }
                if (Reloading && Current.s.magH > 0f)
                {
                    float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rl * 1.6f));
                    float pull = Mathf.Sin(Mathf.PI * Mathf.Clamp01((reloadT - .2f) / .46f));
                    leftLocal = Vector3.Lerp(leftLocal, new Vector3(-.035f,
                        -.09f - Current.s.magH - pull * .15f, Current.s.bodyLen * .55f), reach);
                }
                soldier.ApplyArmIK(modelRoot.TransformPoint(rightLocal),
                                   modelRoot.TransformPoint(leftLocal), holder.rotation, 1f);
            }

            AlignCameraToSight(dt);

            // أعد التسجيل عند العودة للمنظور الثالث أو عند تبديل السلاح، حتى لا تبقى قراءة قديمة.
            if (wasFirstPerson && !rig.firstPerson) weaponAnchorDiagnosticLogged = false;
            wasFirstPerson = rig.firstPerson;
            if (Current.model != diagModel) { diagModel = Current.model; weaponAnchorDiagnosticLogged = false; }

            if (diagOutfit != Outfit) { diagOutfit = Outfit; weaponAnchorDiagnosticLogged = false; }
            if (diagnostics && (diagnostics.IsOpen || Debug.isDebugBuild) &&
                !weaponAnchorDiagnosticLogged && !rig.firstPerson &&
                Time.timeSinceLevelLoad > 3f && Current.model != null)
            {
                int weaponLayer = Current.model.layer;
                bool rendererEnabled = false;
                bool rendererVisible = false;
                Renderer[] weaponRenderers = Current.model.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < weaponRenderers.Length; i++)
                {
                    Renderer renderer = weaponRenderers[i];
                    if (renderer == null) continue;
                    rendererEnabled |= renderer.enabled && renderer.gameObject.activeInHierarchy;
                    rendererVisible |= renderer.enabled && renderer.isVisible;
                }

                bool soldierRootActive = soldier != null && soldier.gameObject.activeInHierarchy;
                bool soldierRootHasEnabledRenderer = false;
                if (soldier != null)
                {
                    Renderer[] soldierRenderers = soldier.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < soldierRenderers.Length; i++)
                    {
                        Renderer renderer = soldierRenderers[i];
                        if (renderer != null && renderer.enabled &&
                            renderer.gameObject.activeInHierarchy)
                        {
                            soldierRootHasEnabledRenderer = true;
                            break;
                        }
                    }
                }

                string parentBone = handAnchor != null && handAnchor.parent != null
                    ? handAnchor.parent.name : "<none>";
                Vector3 weaponWorld = Current.model.transform.position;
                float handDistance = handAnchor != null
                    ? Vector3.Distance(weaponWorld, handAnchor.position) : -1f;
                bool cameraIncludesLayer = (rig.cam.cullingMask & (1 << weaponLayer)) != 0;
                bool soldierRootHidesRenderers =
                    !soldierRootActive || !soldierRootHasEnabledRenderer;

                Debug.Log("[WEAPON-ANCHOR] anchorNull=" + (handAnchor == null) +
                    " parentBone=" + parentBone +
                    " weaponWorld=" + weaponWorld.ToString("F3") +
                    " rendererEnabled=" + rendererEnabled +
                    " rendererVisible=" + rendererVisible +
                    " weaponLayer=" + weaponLayer +
                    " cameraIncludesLayer=" + cameraIncludesLayer +
                    " weaponLossyScale=" + Current.model.transform.lossyScale.ToString("F3") +
                    " handDistance=" + handDistance.ToString("F3") +
                    " soldierRootActive=" + soldierRootActive +
                    " soldierRootHasEnabledRenderer=" + soldierRootHasEnabledRenderer +
                    " soldierRootHidesRenderers=" + soldierRootHidesRenderers);

                // نسخة موجزة تُعرض في لوحة DEV (الترس ثم DEV): A=المرجع فارغ، P=العظمة الأب، W=موضع السلاح،
                // R=Renderer مفعّل، V=ظاهر للكاميرا، L=الطبقة، C=الكاميرا ترسمها، D=المسافة عن اليد، H=جسد الجندي يُرسم، S=الحجم.
                var wInv = System.Globalization.CultureInfo.InvariantCulture;
                string wInfo = "A" + (handAnchor == null ? "1" : "0") +
                    " P:" + (parentBone.Length > 12 ? parentBone.Substring(0, 12) : parentBone) +
                    " W:" + weaponWorld.x.ToString("F1", wInv) + "," + weaponWorld.y.ToString("F1", wInv) + "," + weaponWorld.z.ToString("F1", wInv) +
                    " R" + (rendererEnabled ? "1" : "0") + "V" + (rendererVisible ? "1" : "0") +
                    " L" + weaponLayer +
                    " C" + (cameraIncludesLayer ? "1" : "0") +
                    " D" + handDistance.ToString("F1", wInv) +
                    " H" + (soldierRootHidesRenderers ? "0" : "1") +
                    " S" + Current.model.transform.lossyScale.y.ToString("F2", wInv);
                diagnostics.SetWeaponInfo(wInfo.Length > 80 ? wInfo.Substring(0, 80) : wInfo);
                weaponAnchorDiagnosticLogged = true;
            }
        }

        GameObject BuildModel(WeaponStats s, out Transform muzzle)
        {
            var real = GunModels.Build(s, out muzzle);
            if (real != null) return real;
            var root = new GameObject(s.nameEn).transform;
            var m = new GameObject("Muzzle").transform; m.SetParent(root, false);
            m.localPosition = new Vector3(0, .012f, s.bodyLen + s.barrelLen + .02f);
            muzzle = m;
            return root.gameObject;
        }
    }
}
