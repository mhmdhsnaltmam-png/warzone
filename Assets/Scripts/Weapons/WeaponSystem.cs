using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace WarZone
{
    /// نظام الأسلحة: رصاص فوري وقذائف متحركة، انتشار، ارتداد، إعادة تلقيم، تبديل، تصويب
    [DefaultExecutionOrder(100)]
    public class WeaponSystem : MonoBehaviour
    {
        public class Slot { public WeaponStats s; public int mag, reserve; public GameObject model; public Transform muzzle; public bool imported; }

        public Slot[] slots;
        public int index = -1;
        public delegate void ShotEvent(Vector3 start, Vector3 end, string sound, byte contact = 0);
        public static ShotEvent NetShot;
        public static System.Action<ulong, float> NetHit;
        public Slot Current => slots != null && index >= 0 && index < slots.Length ? slots[index] : null;
        public bool Reloading { get; private set; }
        public bool Aiming { get; private set; }
        public event Action Changed;
        internal event Action AmmoSpent;
        public event Action<bool> HitMarker;   // true = قتل

        const int IgnoreMask = ~(1 << 2);
        PlayerController player; CameraRig rig; SoldierModel soldier; Transform holder, modelRoot;
        RpgProjectiles rockets;
        float lastGreenShot = float.NegativeInfinity;
        bool fireHeld; float pendingUntil, nextFire, bloom, reloadT, switchAnim;
        Transform handAnchor;
        bool weaponAnchorDiagnosticLogged;
        int diagOutfit = -1;
        ErrorOverlay diagnostics;
        internal void BindDiagnostics(ErrorOverlay overlay) => diagnostics = overlay;
        internal void RequestWeaponInfo() => weaponAnchorDiagnosticLogged = false;
        float loweredBlend;
        bool wasFirstPerson;
        GameObject diagModel;
        // Reused explosion query storage avoids a fresh collider array and HashSet per blast.
        readonly Collider[] explosionHits = new Collider[128];
        readonly System.Collections.Generic.HashSet<Health> explosionSeen =
            new System.Collections.Generic.HashSet<Health>();

        public void Init(PlayerController p, CameraRig r)
        {
            player = p; rig = r;
            if (rig) rig.BindCombat(this);
            if (rockets == null) rockets = new RpgProjectiles(1, DetonateRocket);
            else rockets.Clear();
            soldier = p != null ? p.GetComponentInChildren<SoldierModel>(true) : null;
            handAnchor = soldier != null ? soldier.WeaponAnchor : null;
            holder = new GameObject("WeaponHolder").transform;
            modelRoot = new GameObject("Model").transform; modelRoot.SetParent(holder, false);
            var all = WeaponStats.CreateAll();
            slots = new Slot[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                WeaponProgression.Apply(all[i]);

                var sl = new Slot { s = all[i], mag = all[i].mag, reserve = all[i].reserve };
                if (all[i].series >= 0 || all[i].GreenSight) { slots[i] = sl; continue; }
                Sfx.Get(all[i].sound);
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
        internal int InventoryMask => ownedMask;
        internal int InventorySeries => chosenSeries;

        // Restore only the owner's round state. Keep model availability and
        // collection restrictions in the existing selection path.
        internal void RestoreInventory(int[] data)
        {
            ownedMask=data[2];
            RiflesUnlocked=false;
            if(data[6]!=0) UnlockRifles();
            chosenSeries=-1;
            if(data[5]>=0) EquipSeries(data[5]-Arsenal.First,-1);
            if(data[4]>=0 && data[4]!=data[3]) Select(data[4]);
            Select(data[3]);
            if(data[4]<0 && carried!=null)
            {
                if(carried.model)
                {
                    carried.model.SetActive(false);
                    carried.model.transform.SetParent(modelRoot,false);
                }
                carried=null;
                if(sling) sling.gameObject.SetActive(false);
            }
            for(int i=0;i<slots.Length;i++)
            {
                slots[i].mag=data[7+i*2];
                slots[i].reserve=data[8+i*2];
            }
            Changed?.Invoke();
        }
        internal bool EquipSeries(int n, int sight)
        {
            if (!Arsenal.Valid(n, sight) || !CollectionLocks.IsOpen(n) || Reloading || Striking || slots == null) return false;
            int target = Arsenal.First + n;
            var slot = slots[target];
            var stats = Arsenal.Create(n, sight);
            Sfx.Get(stats.sound);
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
            if (slots[i].s.series >= 0) return i == chosenSeries && slots[i].model != null;
            if (slots[i].s.PrivateRifle) return RiflesUnlocked && slots[i].imported;
            return (ownedMask & (1 << i)) != 0;
        }

        internal void UnlockRifles()
        {
            // Keep the additional model out of normal room startup.
            var green = slots[Arsenal.GreenIndex];
            if (!green.model)
            {
                green.model = GunModels.Build(green.s, out green.muzzle);
                if (green.model)
                {
                    green.model.transform.SetParent(modelRoot,false);
                    green.model.SetActive(false);
                    green.imported = true;
                    Sfx.Get(green.s.sound);
                    Sfx.Get("shot_green_fast");
                    Sfx.Get("green_out"); Sfx.Get("green_in"); Sfx.Get("green_rack");
                }
            }
            RiflesUnlocked = true;
            Changed?.Invoke();
        }

        internal void SetLootMode(bool limited)
        {
            rockets?.Clear();
            if (limited) { RiflesUnlocked = false; chosenSeries = -1; }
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
            rockets?.Clear();
            if (slots == null) return;
            foreach (var s in slots)
            {
                if (s == null || s.s == null) continue;
                s.mag = s.s.mag; s.reserve = s.s.reserve;
            }
            fireHeld = false;
            lastGreenShot = float.NegativeInfinity;
            strikeUntil = pendingUntil = nextFire = reloadT = bloom = 0f;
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
                sl.mag = sl.s.mag; sl.reserve = Mathf.Max(sl.reserve,sl.s.reserve+sl.s.mag*2);
                if (index == i) { reloadT = 0f; Changed?.Invoke(); }
                else Select(i);
                return sl.s.nameAr;
            }
            return null;
        }

        public void RefillAmmo(bool allInventory=false)
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                var sl = slots[i];
                if (sl==null || sl.s==null || sl.s.mag<=0) continue;
                // Crate supplies refill every virtual inventory ammo slot,
                // including locked slots, but never change ownership.
                if(!allInventory && (sl.s.series>=0 || (ownedMask & (1<<i))==0)) continue;
                sl.reserve = Mathf.Max(sl.reserve, sl.s.reserve + sl.s.mag * 2);
            }
            Changed?.Invoke();
        }

        // ---------- أوامر الإدخال ----------
        internal void ShowHolder(bool visible) { if (holder != null) holder.gameObject.SetActive(visible); }
        internal bool TriggerActive => fireHeld || Time.time < pendingUntil;

        public void PressFire(bool down)
        {
            fireHeld = down;
            if (!down) return;
            if (rig && rig.OffsetView) rig.CombatView();
            pendingUntil = Time.time + .25f;
        }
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
        RackSurface slingSurface;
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
            sling.localScale = Vector3.one * RackSurface.GunScale;
            slingSurface = RackSurface.Gun(carried.model.transform);
        }

        internal readonly DanceMotion Dance = new DanceMotion();
        bool CanDance => soldier && player && player.isActiveAndEnabled && !player.OnTransport &&
            !player.Dropping && player.GroundedNow && !player.IsMoving && player.stance == Stance.Stand &&
            !Aiming && !Reloading && !fireHeld && Time.time >= pendingUntil && !Striking &&
            (!GameUI.Instance || GameUI.Instance.CastProgress < 0f);

        internal bool BeginDance(byte id)
        {
            if (!CanDance) return false;
            if (Dance.Sample(soldier.DanceAnimator, id, DanceMotion.Clock)) return true;
            Dance.Stop();
            return false;
        }

        void UpdateSling()
        {
            if (sling == null) return;
            bool show = carried != null && carried.model && !rig.firstPerson && !scopeHidden && soldier != null &&
                soldier.BodyVisible && soldier.isActiveAndEnabled && player.isActiveAndEnabled;
            if (sling.gameObject.activeSelf != show) sling.gameObject.SetActive(show);
            if (!show) return;
            slingSurface.Place(sling,soldier.CarryPose,BackPack.Selected);
        }

        public void Select(int i)
        {
            if (!Available(i) || i == index) return;
            if (slots[i] == null || slots[i].s == null || slots[i].model == null) return;
            Dance.Stop();
            StopAllCoroutines(); Reloading = false; reloadT = 0;
            if (scopeHidden) RestoreScopeView();
            StowPrevious();
            if (Aiming && Arsenal.Blade(slots[i].s.series)) SetAim(false);
            lastGreenShot = float.NegativeInfinity;
            index = i; slots[i].model.SetActive(true); switchAnim = 1f; pendingUntil = 0;
            if (rig != null) rig.SetAim(Aiming, Current.s.adsFov, Current.s.optic);
            if (!Arsenal.Blade(Current.s.series))
                Sfx.Play2D(Current.s.GreenSight ? "green_rack" : "aks_fast", .5f);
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
            bool blade = Current != null && Arsenal.Blade(Current.s.series);
            if (blade) Sfx.Play2D(Current.s.sound, .65f);
            var eye = player.transform.position + Vector3.up * (player.EyeHeight - .12f);
            Ray ray = rig.CombatView();
            Vector3 point = ray.GetPoint(8f);
            if (Physics.Raycast(ray, out var aimHit, 12f, IgnoreMask, QueryTriggerInteraction.Ignore)) point = aimHit.point;
            var forward = (point - eye).normalized;
            if (Vector3.Dot(forward, ray.direction) < .2f ||
                !Physics.SphereCast(eye, .14f, forward, out var hit, 1.65f, IgnoreMask,
                    QueryTriggerInteraction.Ignore)) return;
            var victim = hit.collider.GetComponentInParent<Health>();
            if (victim == null || victim.IsDead || victim.gameObject == player.gameObject)
            {
                Fx.Impact(hit.point, hit.normal, false);
                if (blade) Sfx.Play("spark", hit.point, .45f, Current.s.series == 3 ? 1.2f : .78f);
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
            Sfx.Play2D(c.s.GreenSight ? "green_out" : "aks_out", .6f);
            bool inPlayed = false;
            bool rackPending = c.s.GreenSight || c.mag == 0 && c.s.blast <= 0f;
            for (float t = 0; t < c.s.reloadTime; t += Time.deltaTime)
            {
                reloadT = t / c.s.reloadTime;
                if (!inPlayed && reloadT > .6f) { Sfx.Play2D(c.s.GreenSight ? "green_in" : "aks_in", .7f); inPlayed = true; }
                if (rackPending && reloadT >= .82f)
                {
                    rackPending = false;
                    // Choose the recording that fits the remaining animation, including upgrades.
                    if (c.s.GreenSight) Sfx.Play2D("green_rack", .64f);
                    else
                    {
                        float remaining = c.s.reloadTime - t;
                        bool fast = remaining < .52f;
                        float duration = fast ? .19125f : .52f;
                        Sfx.Play2D(fast ? "aks_fast" : "aks_rack", .64f,
                            Mathf.Clamp(duration / remaining, 1f, 1.25f));
                    }
                }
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
            rockets?.Tick(dt);
            bloom = Mathf.MoveTowards(bloom, 0, dt * 5f);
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

        static Vector3 SpreadDirection(Vector3 aim, float spread) =>
            Quaternion.AngleAxis(Random.value * 360f, aim) *
            (Quaternion.AngleAxis(Random.Range(0f, spread), Vector3.Cross(aim, Vector3.up).normalized) * aim);

        bool LaunchRocket(WeaponStats stats, Vector3 cameraOrigin, Vector3 dir, ref Vector3 muzzle, out Vector3 target)
        {
            target = TraceShot(cameraOrigin, dir, stats.range, out var aimHit)
                ? aimHit.point : cameraOrigin + dir * stats.range;
            Vector3 eye = player.transform.position + Vector3.up * player.EyeHeight;
            // SphereCast misses an initial overlap. Sweep up to the muzzle too, and
            // retain the thin check for a surface already touching the eye.
            Vector3 barrel = muzzle - eye;
            if (Physics.SphereCast(eye, RpgProjectiles.Radius, barrel.normalized, out var cover,
                    barrel.magnitude, IgnoreMask, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(eye, muzzle, out cover, IgnoreMask, QueryTriggerInteraction.Ignore))
            {
                muzzle = eye;
                target = cover.point;
            }
            else if (Vector3.Dot(target - muzzle, dir) <= 0f)
            {
                // Never turn a rocket back toward the shooter for an over-shoulder camera hit.
                target = muzzle + dir * stats.range;
            }
            return rockets != null && rockets.TryLaunch(muzzle, target, stats);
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
            player.sprinting = false;
            var s = c.s; var ct = rig.cam.transform;
            float spread = ComputeSpread(); bool anyHit = false, kill = false;
            Vector3 mp = c.muzzle.position;
            // Only suppress foreground effects on this shooter. Preserve hit
            // feedback, projectile simulation and the remote shot event.
            bool showLocalFx = !Aiming && !scopeHidden && !rig.ClearSight;
            int tracerLimit = showLocalFx ? (Application.isMobilePlatform ? 1 : 3) : 0;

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

            byte firstContact = 0;
            Vector3 firstEnd = ct.position + ct.forward * s.range;
            bool rocket = Arsenal.FiresRpg(s.series);
            if (rocket && !LaunchRocket(s, ct.position, SpreadDirection(aim, spread), ref mp, out firstEnd))
                return false;
            c.mag--;
            nextFire = Time.time + 1f / s.fireRate;
            int pellets = rocket ? 0 : s.pellets;
            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = SpreadDirection(aim, spread);
                Vector3 end;
                if (TraceShot(ct.position, dir, s.range, out var hit))
                {
                    end = hit.point;
                    if (p == 0) firstEnd = end;
                    if (s.blast > 0f)
                    {
                        Explode(hit.point + hit.normal * .2f, s, ref anyHit, ref kill);
                        if (showLocalFx) Fx.Tracer(mp, end);
                        continue;
                    }
                    float dmg = s.damage * Mathf.Lerp(1f, .5f, hit.distance / s.range);
                    var remote = hit.collider.GetComponentInParent<WarZone.Net.RemotePlayer>();
                    if (remote != null && remote.Alive)
                    {
                        NetHit?.Invoke(remote.ClientId, dmg);
                        anyHit = true;
                        byte actorCue = ImpactCue.Show(hit,true);
                        if (p == 0) firstContact = actorCue;
                        if (p < tracerLimit) Fx.Tracer(mp, end);
                        continue;
                    }
                    var h = hit.collider.GetComponentInParent<Health>();
                    bool actor = h != null && !h.IsDead;
                    if (actor)
                    {
                        if (hit.collider.name == "Head" || HitHead(ct.position, dir, hit)) dmg *= 2f;
                        h.Damage(dmg, gameObject);
                        anyHit = true; kill |= h.IsDead;
                    }
                    byte cue = ImpactCue.Show(hit,actor);
                    if (p == 0) firstContact = cue;
                }
                else
                {
                    end = ct.position + dir * s.range;
                    if (p == 0) firstEnd = end;
                }
                if (p < tracerLimit) Fx.Tracer(mp, end);
            }

            if (showLocalFx && s.series != 24) { Fx.Muzzle(c.muzzle,s); SheetFx.EjectShell(c.muzzle,s); }
            EnemyAI.NotifyGunshot(mp, s.cls == WeaponClass.Pistol ? 45f : 90f);
            // A single sound per confirmed round. Send the choice with the existing shot event.
            string shotSound = s.sound;
            if (s.GreenSight)
            {
                if (Time.time - lastGreenShot <= 1.65f / s.fireRate)
                    shotSound = "shot_green_fast";
                lastGreenShot = Time.time;
            }
            Sfx.PlayWeapon(shotSound, mp, Random.Range(.96f, 1.04f));
            NetShot?.Invoke(mp, firstEnd, shotSound, firstContact);
            rig.RecordShot();
            bloom = Mathf.Min(bloom + s.spreadHip * .12f, s.spreadHip * .8f);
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

        void DetonateRocket(Vector3 pos, WeaponStats stats)
        {
            bool hit = false, killed = false;
            Explode(pos, stats, ref hit, ref killed);
            if (!hit) return;
            HitMarker?.Invoke(killed);
            Sfx.Play2D("hit", .5f);
        }

        static readonly WeaponStats Naval = new WeaponStats { series=0, damage=120f, blast=15f };
        internal void NavalImpact(Vector3 point)
        {
            bool hit=false, killed=false;
            Explode(point, Naval, ref hit, ref killed);
        }

        static readonly WeaponStats Mosaic = new WeaponStats { damage=75f, blast=6f };
        static readonly WeaponStats Flame = new WeaponStats { damage=120f, blast=4f };
        static readonly WeaponStats Pulse = new WeaponStats { damage=25f, blast=5f };

        internal void DetonateThrowable(Vector3 pos, byte kind)
        {
            bool hit = false, killed = false;
            var stats = kind==1 ? Mosaic : kind==2 ? Flame : kind==3 ? Pulse : ThrowableStats;
            Explode(pos, stats, ref hit, ref killed, kind);
            if (kind==3)
                foreach (var bot in EnemyAI.All)
                    if (bot && bot.isActiveAndEnabled && !bot.IsDead && (bot.transform.position-pos).sqrMagnitude<=25f)
                        bot.JamFire(3f);
            if (hit) HitMarker?.Invoke(killed);
        }

        void Explode(Vector3 pos, WeaponStats s, ref bool anyHit, ref bool kill, int grenadeKind=-1)
        {
            if (grenadeKind>=0)
            {
                Fx.GrenadeBurst(pos,grenadeKind);
                Net.NetWorldSync.GrenadeBurst(pos,(byte)grenadeKind);
            }
            else if (ReferenceEquals(s,Naval))
            {
                Fx.FleetBlast(pos,false);
                Net.NetWorldSync.FleetImpact(pos,false);
            }
            else
            {
                Fx.Explosion(pos, s.blast);
                Net.NetWorldSync.Explosion(pos, s.blast);
            }
            if(ReferenceEquals(s,Naval)) Sfx.BuildingBlast(pos);
            else Sfx.Play("explosion", pos, 1f, 1f, .9f);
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
            bool fragments = ReferenceEquals(s,ThrowableStats) || ReferenceEquals(s,Mosaic);
            bool isGrenade = fragments || ReferenceEquals(s,Flame) || ReferenceEquals(s,Pulse);
            bool halfHealth = fragments && (h.GetComponent<PlayerController>() || h.GetComponent<EnemyAI>() || h.GetComponent<Net.RemotePlayer>());
            float peak = halfHealth ? h.maxHealth * .5f : s.damage;
            float damage = peak * (1f - Mathf.Clamp01(d / s.blast));
            var remote = (s.series >= 0 || isGrenade) && s.blast > 0 ? col.GetComponentInParent<Net.RemotePlayer>() : null;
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
        internal string HoloFrameId { get; set; }
        bool scopeHidden;
        internal bool ScopeHidden => scopeHidden;
        GameObject scopeModel;
        readonly System.Collections.Generic.List<Renderer> scopeHiddenRenderers =
            new System.Collections.Generic.List<Renderer>();

        LineRenderer greenBeam;
        void UpdateGreenBeam()
        {
            if (!Current.s.GreenSight || !Current.muzzle || !holder.gameObject.activeInHierarchy ||
                !rig.isActiveAndEnabled || !player.isActiveAndEnabled || player.Dropping ||
                Aiming || rig.AdsProgress > .01f || scopeHidden || Reloading || Dance.Id != 0 ||
                switchAnim > .1f || Time.timeScale <= 0f || GameUI.SettingsOpen) return;
            if (!greenBeam)
            {
                if (!Fx.Mat) return;
                var go = new GameObject("GreenSightBeam");
                go.transform.SetParent(transform,false);
                greenBeam = go.AddComponent<LineRenderer>();
                greenBeam.sharedMaterial = Fx.Mat;
                greenBeam.useWorldSpace = true;
                greenBeam.positionCount = 2;
                greenBeam.startWidth = .003f;
                greenBeam.endWidth = .009f;
                greenBeam.startColor = new Color(.12f,1f,.24f,.72f);
                greenBeam.endColor = new Color(.05f,1f,.15f,.24f);
                greenBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                greenBeam.receiveShadows = false;
            }
            // Cosmetic only. Stop at geometry without modifying the firing ray.
            var origin = Current.muzzle.position + Current.muzzle.up * .028f;
            var direction = Current.muzzle.forward;
            bool blocked = Physics.Raycast(origin,direction,out var hit,24f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            greenBeam.SetPosition(0,origin);
            greenBeam.SetPosition(1,blocked ? hit.point : origin+direction*24f);
            greenBeam.enabled = true;
        }

        void OnDisable()
        {
            if (greenBeam) greenBeam.enabled = false;
            if(modelRoot) modelRoot.localScale=Vector3.one;
            rockets?.Clear();
            Dance.Stop();
            if (scopeHidden) RestoreScopeView();
            if (soldier)
            {
                soldier.ShowFirstPersonArms(false);
            }
            if (sling != null) sling.gameObject.SetActive(false);
            fireHeld = false;
            pendingUntil = 0f;
        }

        void OnDestroy() => rockets?.Release();

        void UpdateScopeView()
        {
            bool want = false;
            if (Current != null && rig != null && rig.cam != null &&
                (Aiming || (scopeHidden && scopeModel == Current.model)) &&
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
            if (HasMountedHolo && HoloFrameId != Current.s.id) return;
            scopeHidden = true;
            scopeModel = Current.model;
            scopeHiddenRenderers.Clear();
            if (holder != null)
            {
                var rs = scopeScratch;
                rs.Clear();
                holder.GetComponentsInChildren<Renderer>(false,rs);
                for (int i = 0; i < rs.Count; i++)
                {
                    if (rs[i] == null || !rs[i].enabled) continue;
                    rs[i].enabled = false; scopeHiddenRenderers.Add(rs[i]);
                }
            }
            rig.RefreshBody();
        }

        // ---------- تصويب M4 عبر السكوب الحقيقي ----------
        // Align the sight to the settled camera, never the camera to animated geometry.
        Vector3 restPos; Quaternion restRot = Quaternion.identity;   // وضع السلاح بدون ارتداد
        GameObject sightCacheFor;
        Transform mountedHolo;
        Vector3 mountedRear, mountedSpan;
        readonly System.Collections.Generic.List<MeshFilter> sightScratch = new System.Collections.Generic.List<MeshFilter>(8);
        public bool HasMountedHolo
        {
            get
            {
                if (Current == null || Current.model == null ||
                    (Current.s.id != "m4_ice" && Current.s.id != "m4_fire")) return false;
                if (sightCacheFor != Current.model)
                {
                    sightCacheFor = Current.model;
                    mountedHolo = null;
                    sightCacheFor.GetComponentsInChildren<MeshFilter>(true, sightScratch);
                    foreach (var filter in sightScratch)
                        if (filter.sharedMesh != null && IsUnderSight(filter.transform))
                        {
                            // Cache the rigid optic in model space, never subtract two
                            // kilometre-scale positions or invert last frame's recoil.
                            Transform node = filter.transform;
                            var local = Matrix4x4.identity;
                            while (node && node != modelRoot)
                            {
                                local = Matrix4x4.TRS(node.localPosition,node.localRotation,node.localScale) * local;
                                node = node.parent;
                            }
                            if (!node) continue;
                            mountedRear = local.MultiplyPoint3x4(new Vector3(0f,.0475f,-.0473f));
                            mountedSpan = local.MultiplyVector(Vector3.up * .0675f);
                            mountedHolo = filter.transform;
                            break;
                        }
                    sightScratch.Clear();
                }
                return mountedHolo != null;
            }
        }

        // Relative to the holder, in metres, with the same framing in both views.
        Vector3 HoloEyeOffset()
        {
            Vector3 scale = Vector3.Scale(holder.localScale, modelRoot.localScale);
            Vector3 rearLocal = Vector3.Scale(mountedRear, scale);
            float height = Vector3.Scale(mountedSpan, scale).magnitude;
            float halfFov = Mathf.Clamp(rig.cam.fieldOfView, 10f, 120f) * .5f * Mathf.Deg2Rad;
            float distance = height / (2f * .56f * Mathf.Tan(halfFov));
            return rearLocal - Vector3.forward * distance;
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
            if (rig) rig.RefreshBody();
        }

        // ---------- عرض السلاح ----------
        void LateUpdate()
        {
            if (greenBeam) greenBeam.enabled = false;
            if (Current?.s == null || player == null || rig == null || rig.cam == null ||
                holder == null || modelRoot == null) return;
            // The held model is outside the soldier hierarchy. Leave vehicle holder ownership intact.
            if (modelRoot.gameObject.activeSelf == player.OnTransport)
                modelRoot.gameObject.SetActive(!player.OnTransport);
            if (player.OnTransport)
            {
                if (sling && sling.gameObject.activeSelf) sling.gameObject.SetActive(false);
                if (soldier) soldier.ShowFirstPersonArms(false);
                return;
            }
            modelRoot.localScale=Vector3.one;
            UpdateScopeView();
            UpdateWeaponPose();
            UpdateGreenBeam();
            UpdateSling();
        }

        Transform parkedModel;
        RackSurface leftRack;
        void ParkActive(Transform cameraTransform)
        {
            int bag=BackPack.Selected;
            if(bag<0 || !soldier || !soldier.BodyVisible || rig.firstPerson || !Current.model ||
                !player.isActiveAndEnabled || !soldier.isActiveAndEnabled)
            {
                holder.SetPositionAndRotation(cameraTransform.position-cameraTransform.up*2f-cameraTransform.forward,cameraTransform.rotation);
                return;
            }
            if(parkedModel!=Current.model.transform || !parkedModel)
            {
                parkedModel=Current.model.transform;
                leftRack=RackSurface.Gun(parkedModel);
            }
            modelRoot.localPosition=Vector3.zero;
            modelRoot.localRotation=Quaternion.identity;
            modelRoot.localScale=Vector3.one*RackSurface.GunScale;
            leftRack.Place(holder,soldier.CarryPose,bag,true);
        }

        void UpdateWeaponPose()
        {
            float dt = Time.deltaTime; var ct = rig.cam.transform;
            bool view = rig.firstPerson && !scopeHidden && player.isActiveAndEnabled && !player.OnTransport &&
                holder.gameObject.activeInHierarchy && rig.isActiveAndEnabled;
            bool usedArmRig = soldier && soldier.isActiveAndEnabled && soldier.HasArmRig;
            if (soldier) soldier.ShowFirstPersonArms(view && usedArmRig);
            if (Dance.Id != 0)
            {
                if (CanDance && !rig.firstPerson && Dance.Sample(soldier.DanceAnimator, Dance.Id, Dance.Started))
                {
                    ParkActive(ct);
                    return;
                }
                Dance.Stop();
            }
            float gesture = GameUI.Instance ? GameUI.Instance.CastProgress : -1f;
            if (gesture >= 0f)
            {
                pendingUntil=0;
                fireHeld=false;
                ParkActive(ct);
                if (soldier)
                {
                    soldier.ApplyAimPose(rig.pitch,1);
                    soldier.CastGesture(ct.rotation,gesture,GameUI.Instance.CastingSkill);
                }
                return;
            }
            Current.s.GetGrips(Current.imported, out Vector3 rightLocal, out Vector3 leftLocal);
            bool rocket = Arsenal.FiresRpg(Current.s.series);
            if (!rocket) DispatchShot();
            if (rig.firstPerson)
            {
                var stats = Current.s;
                bool kit = Arsenal.Mountable(stats.series);
                bool reflex = kit && stats.sight >= 0 && Arsenal.Zoom(stats.sight) == 1;
                float depth = reflex ? Arsenal.ReflexDepth(stats.series) : .4f;
                // Frame the firing hand, not the mesh pivot (very different on launchers).
                Vector3 hip = kit ? new Vector3(.175f, -.162f, .35f)
                    : new Vector3(.15f, -.125f, .42f) - rightLocal * holder.localScale.x;
                // Keep both endpoints live on release so reversing ADS never
                // restarts from hip or reuses a previous weapon's offset.
                float aim = rig.AimWeight;
                Vector3 target = aim > 0f ? new Vector3(0, -Arsenal.SightHeight(stats), depth) : hip;
                if (aim > 0f && HasMountedHolo) target = -HoloEyeOffset();
                else if (aim > 0f && !kit && stats.optic != Optic.Acog && stats.optic != Optic.Scope8)
                {
                    // Preserve the sight line while keeping the trigger hand in
                    // frame on deep receivers and at the peak of recoil.
                    float halfFov = Mathf.Clamp(stats.adsFov, 30f, 90f) * (.5f * Mathf.Deg2Rad);
                    float required = (-target.y - rightLocal.y) / Mathf.Tan(halfFov) - rightLocal.z;
                    target.z = Mathf.Max(target.z, required + .065f);
                }
                Vector3 fpsOffset = rig.WeaponOffset(hip, target);
                Quaternion pose = ct.rotation;
                if (kit)
                {
                    float side = 1f - aim;
                    pose *= Quaternion.Euler(-3f * side, -6f * side, 0);
                }
                holder.SetPositionAndRotation(ct.TransformPoint(fpsOffset), pose);
            }
            else
            {
                // حدّث مرجع اليد عند تبديل الزي/الشخصية أثناء اللعب.
                handAnchor = soldier != null ? soldier.WeaponAnchor : null;
                Quaternion r = Quaternion.Euler(rig.pitch, rig.yaw, 0);
                if (usedArmRig)
                {
                    // وضعية حمل احترافية: السلاح عند الكتف باتجاه التصويب، واليدان تمسكانه بـ IK.
                    float lower = Aiming || TriggerActive || rig.ShotRecovery || Reloading || Striking ? 0f :
                        Mathf.Max(player.sprinting && player.GroundedNow ? 1f : 0f, soldier.AirCarry);
                    loweredBlend = Mathf.MoveTowards(loweredBlend, lower, dt * 4f);
                    float carry = rig.CarryWeight(loweredBlend);
                    soldier.ApplyAimPose(rig.pitch, 1f - carry * .6f, Aiming);
                    Quaternion gunRot = r * Quaternion.Euler(carry * 14f, carry * -8f, 0f);
                    holder.SetPositionAndRotation(soldier.HoldOrigin(gunRot, Current.s, leftLocal), gunRot);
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
            if (rig.SightWeight > 0f && HasMountedHolo)
            {
                // World-space holder is independent of the soldier's shoulder.
                // The same settled eye and rotation drive the reticle and equipment.
                Vector3 sight = ct.position - ct.rotation * HoloEyeOffset();
                float weight = rig.SightWeight;
                holder.SetPositionAndRotation(Vector3.Lerp(holder.position, sight, weight),
                    Quaternion.Slerp(holder.rotation, ct.rotation, weight));
            }
            float rl = Reloading ? Mathf.Sin(reloadT * Mathf.PI) : 0f;
            float strike = Striking ? Mathf.Sin(Mathf.PI * (strikeUntil - Time.time) / .38f) : 0f;
            // Ease the visual endpoints without changing reload or trigger timing.
            float switchEase = Mathf.SmoothStep(0f, 1f, switchAnim);
            float tilt = Mathf.SmoothStep(0f, 1f, rl);
            restPos = new Vector3(-strike * .09f, -tilt * .12f - switchEase * .25f, strike * .23f);
            restRot = Quaternion.Euler(tilt * 40f + switchEase * 50f, -strike * 24f, strike * 16f);
            modelRoot.localPosition = restPos;
            modelRoot.localRotation = restRot;
            // Sample this frame's muzzle after the holder has followed the shoulder or camera.
            if (rocket) DispatchShot();

            if (usedArmRig && (!rig.firstPerson || view))
            {
                float support = 1f;
                if (Reloading && Current.s.magH > 0f)
                {
                    float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rl * 1.6f));
                    support -= reach;
                    float pull = Mathf.Sin(Mathf.PI * Mathf.Clamp01((reloadT - .2f) / .46f));
                    leftLocal = Vector3.Lerp(leftLocal, new Vector3(-.035f,
                        -.09f - Current.s.magH - pull * .15f, Current.s.bodyLen * .55f), reach);
                }
                soldier.ApplyArmIK(modelRoot.TransformPoint(rightLocal),
                    modelRoot.TransformPoint(leftLocal), modelRoot.rotation, Current.s.IsHandgun,
                    support, view ? ct : null);
            }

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
