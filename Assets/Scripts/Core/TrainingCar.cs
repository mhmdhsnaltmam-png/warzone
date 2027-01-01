using UnityEngine;

namespace WarZone
{
    public sealed class TrainingCar : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<TrainingCar> Cars = new System.Collections.Generic.List<TrainingCar>(7);
        internal static TrainingCar Instance { get; private set; }

        internal static void BoardNearest(PlayerController player, CameraRig rig, WeaponSystem weapons, GameUI hud)
        {
            if (player == null || Instance != null) return;
            TrainingCar closest = null;
            float best = float.PositiveInfinity;
            foreach (var car in Cars)
            {
                if (car == null || !car.isActiveAndEnabled || !Net.NetLobby.SeatFree(car.Index)) continue;
                float distance = (car.transform.position - player.transform.position).sqrMagnitude;
                if (distance < best) { closest = car; best = distance; }
            }
            var jet = JetFlight.Instance;
            if (jet != null && jet.TryBoardNearby(best)) return;
            if (closest == null) { Net.NetLobby.Toast("لا توجد مركبة متاحة"); return; }
            if (best > closest.Reach * closest.Reach)
            {
                var at = closest.transform.position;
                Net.NetLobby.Toast("أقرب مركبة على بعد " + Mathf.CeilToInt(Mathf.Sqrt(best)) +
                    " م  (" + Mathf.RoundToInt(at.x) + " ، " + Mathf.RoundToInt(at.z) + ")");
                return;
            }
            if (Net.NetLobby.InRoom) Net.NetLobby.RequestCar(closest.Index);
            else closest.Enter(player, rig, weapons, hud);
        }
        internal const int VehicleCount = 7;
        internal static bool IsBoatSlot(int id) => id == 2 || id == 3;
        internal void SetCarSlot(byte id) { if (!Boat && id < VehicleCount && !IsBoatSlot(id)) Index = id; }
        internal bool Boat { get; private set; }
        internal float Reach => Boat ? 8.6f : 6.5f;
        internal byte Index { get; private set; }
        internal static TrainingCar At(int i)
        {
            foreach (var car in Cars) if (car != null && car.Index == i) return car;
            return null;
        }

        // Visual seat anchors use the vehicle's own orientation, not world axes.
        internal bool PassengerStopped => Mathf.Abs(speed)<1.5f;
        internal Quaternion PassengerHeading => Quaternion.LookRotation(Forward, transform.up);
        internal Vector3 SeatAnchor(bool passenger)
        {
            Vector3 right = PassengerHeading * Vector3.right;
            float width = hull ? (lateral ? hull.size.z : hull.size.x) : 1.5f;
            float side = Mathf.Clamp(width * .22f, .32f, .65f);
            float seatHeight = hull ? Mathf.Clamp(hull.center.y + hull.size.y * .08f, .35f, 1.05f) : .55f;
            return transform.position + transform.up * (seatHeight - .66f) + right * (passenger ? side : -side);
        }

        internal void ResetCar()
        {
            if (driver != null) Leave(true, false);
            transform.SetPositionAndRotation(parked, facing);
        }

        internal void Place(Vector3 point, float yaw)
        {
            if (driver != null) return;
            Quaternion flat=Quaternion.Euler(0f,yaw,0f);
            transform.SetPositionAndRotation(point,Boat ? flat : AxlePose(point,flat));
        }

        const int World = ~(1 << 2);
        BoxCollider hull;
        PlayerController driver;
        CameraRig view;
        WeaponSystem guns;
        GameUI ui;
        Vector3 entry, parked;
        Quaternion facing;
        float speed;
        float chaseDistance;
        Quaternion chaseRotation;
        int layer;
        bool lateral;
        Vector3 Forward => lateral ? transform.right : transform.forward;

        void Awake()
        {
            hull = GetComponent<BoxCollider>();
            if (hull == null) return;
            lateral = hull.size.x > hull.size.z;
            var launch = GetComponent<RiverLaunch>();
            Boat = launch != null;
            Index = Boat ? launch.Slot : (byte)(transform.position.z < 0f ? 0 : 1);
            gameObject.AddComponent<VehicleTrail>().Init(Boat, lateral);
            Cars.Add(this);
            parked = transform.position;
            facing = transform.rotation;
            layer = gameObject.layer;
        }

        internal void Enter(PlayerController p, CameraRig r, WeaponSystem w, GameUI hud)
        {
            if (Instance != null || driver != null || p == null || r == null || w == null || !p.isActiveAndEnabled || !w.isActiveAndEnabled ||
                !r.isActiveAndEnabled || !p.GroundedNow || p.Dropping) return;
            Instance = this;
            driver = p;
            view = r;
            guns = w;
            ui = hud;
            entry = p.transform.position;
            gameObject.layer = 2;
            speed = 0f;
            chaseRotation = Quaternion.LookRotation(Forward, Vector3.up);
            chaseDistance = 6.3f;
            guns.SetAim(false);
            guns.enabled = false;
            guns.ShowHolder(false);
            view.enabled = false;
            if (view.body != null) view.body.gameObject.SetActive(false);
            p.enabled = false;
            p.GetComponent<CharacterController>().enabled = false;
            ui.DriveMode(true);
        }

        static bool Ground(Vector3 pos, out RaycastHit hit)
        {
            return Physics.Raycast(pos + Vector3.up * .6f, Vector3.down, out hit, 1.2f,
                World, QueryTriggerInteraction.Ignore) && hit.normal.y > .85f;
        }

        // The old level box could catch the road before the front axle reached a ramp.
        // Test both axle contacts in the same heading frame used by parked/replicated cars.
        Quaternion AxlePose(Vector3 centre, Quaternion flat)
        {
            Vector3 direction = flat * (lateral ? Vector3.right : Vector3.forward);
            Vector3 contact = direction*1.52f;
            if (!Ground(centre+contact,out var front) || !Ground(centre-contact,out var rear))
                return flat;
            Vector3 slope = front.point-rear.point;
            if (Mathf.Abs(slope.y)>.95f) return flat;
            return Quaternion.FromToRotation(direction,slope.normalized)*flat;
        }

        void Update()
        {
            if (driver == null) return;
            Vector2 stick = driver.joystick != null ? driver.joystick.Value : Vector2.zero;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            speed = Mathf.MoveTowards(speed, stick.y * (stick.y < 0 ? 6f : Boat ? 12f : 16f), (Boat ? 7f : 12f) * dt);
            var turn = Quaternion.AngleAxis(stick.x * (Boat ? .85f : Mathf.Clamp(speed * .25f, -1f, 1f)) * 85f * dt, Vector3.up);
            var rot = turn * Quaternion.Euler(0f,transform.eulerAngles.y,0f);
            Vector3 next = transform.position + rot * (lateral ? Vector3.right : Vector3.forward) * (speed * dt);
            var half = hull.size * .5f;
            half.y = Mathf.Max(.1f, half.y - .16f);
            if (Boat)
            {
                Vector3 axis = rot * Vector3.forward * 1.85f;
                if (RiverLaunch.Afloat(next) && RiverLaunch.Afloat(next+axis) && RiverLaunch.Afloat(next-axis)
                    && !Physics.CheckBox(next + Vector3.up * .44f, new Vector3(.95f,.46f,2.3f),
                        rot, World, QueryTriggerInteraction.Ignore))
                    transform.SetPositionAndRotation(next, rot);
                else speed = 0f;
            }
            else if (Ground(next,out var hit) && hit.point.y > River.SurfaceAt(hit.point))
            {
                rot=AxlePose(hit.point,rot);
                if (!Physics.CheckBox(hit.point + rot * hull.center,half,rot,World,QueryTriggerInteraction.Ignore))
                    transform.SetPositionAndRotation(hit.point, rot);
                else speed = 0f;
            }
            else speed = 0f;
            driver.transform.position = transform.position;
        }

        void LateUpdate()
        {
            if (!driver || !view || !view.cam || Time.deltaTime <= 0f || view.enabled) return;
            float dt = Time.deltaTime;
            float pace = Mathf.Clamp01(Mathf.Abs(speed) / (Boat ? 12f : 16f));
            chaseRotation = Quaternion.Slerp(chaseRotation, Quaternion.LookRotation(Forward, Vector3.up),
                1f - Mathf.Exp(-14f * dt));
            float roof = Mathf.Max(1.7f, hull.bounds.max.y - transform.position.y + .27f);
            Vector3 anchor = transform.position + Vector3.up * 1.45f;
            Vector3 pivot = CameraClearance.Offset(view.cam, anchor, Vector3.up * (roof - 1.45f), .16f, World);
            Quaternion orbit = chaseRotation * view.VehicleView.Step(dt);
            Vector3 offset = Vector3.up * (2f + .35f * pace) - orbit * Vector3.forward * (6f + pace);
            float distance = offset.magnitude;
            Vector3 dir = offset / distance;
            distance = CameraClearance.Reach(view.cam, pivot, dir, distance, .24f, World);
            chaseDistance = Mathf.Min(distance, Mathf.Lerp(chaseDistance, distance, 1f - Mathf.Exp(-8f * dt)));
            view.cam.transform.SetPositionAndRotation(pivot + dir * chaseDistance, Quaternion.LookRotation(-dir));
            view.cam.fieldOfView = Mathf.Lerp(view.cam.fieldOfView, view.baseFov + pace * 5f, 1f - Mathf.Exp(-6f * dt));
        }

        internal void Leave(bool force, bool notify = true)
        {
            if (driver == null) return;
            Vector3 side = Vector3.Cross(Vector3.up, Forward);
            Vector3 exit = entry;
            bool clear = false;
            for (int i = 0; i < (Boat ? 18 : 2); i++)
            {
                float gap = 2.2f + (i / 2) * .85f;
                var candidate = transform.position + (i % 2 == 0 ? side : -side) * gap;
                if (Boat) candidate.y = 0f;
                if (!Ground(candidate, out var hit)) continue;
                if (Boat && (hit.point.y < River.Level + .06f ||
                    Physics.Linecast(transform.position + Vector3.up * 1.45f, hit.point + Vector3.up * .9f,
                        World, QueryTriggerInteraction.Ignore))) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .42f, hit.point + Vector3.up * 1.55f,
                    .38f, World, QueryTriggerInteraction.Ignore)) continue;
                exit = hit.point + Vector3.up * .05f;
                clear = true;
                break;
            }
            if (!clear && !force) { Net.NetLobby.Toast(Boat ? "اقترب من الضفة للنزول" : "حرّك السيارة لتوفير مكان للنزول"); return; }
            if (notify) Net.NetLobby.ParkCar(this);
            if (!clear && Boat) exit = transform.position + Vector3.up;
            gameObject.layer = layer;
            driver.Teleport(exit);
            driver.enabled = true;
            guns.enabled = true;
            guns.ShowHolder(true);
            if (view.body != null) view.body.gameObject.SetActive(true);
            view.enabled = true;
            ui.DriveMode(false);
            driver = null;
            Instance = null;
        }

        void OnDestroy() { Cars.Remove(this); if (Instance == this) Instance = null; }
    }
}
