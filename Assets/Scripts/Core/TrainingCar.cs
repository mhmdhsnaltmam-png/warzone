using UnityEngine;

namespace WarZone
{
    public sealed class TrainingCar : MonoBehaviour
    {
        internal static TrainingCar Instance { get; private set; }
        const int World = ~(1 << 2);
        BoxCollider hull;
        PlayerController driver;
        CameraRig view;
        WeaponSystem guns;
        GameUI ui;
        Vector3 entry, parked;
        Quaternion facing;
        float speed;
        int layer;
        bool lateral;
        Vector3 Forward => lateral ? transform.right : transform.forward;

        void Awake()
        {
            hull = GetComponent<BoxCollider>();
            if (hull == null) return;
            lateral = hull.size.x > hull.size.z;
            Instance = this;
            parked = transform.position;
            facing = transform.rotation;
            layer = gameObject.layer;
        }

        internal void Enter(PlayerController p, CameraRig r, WeaponSystem w, GameUI hud)
        {
            if (driver != null || !p.isActiveAndEnabled || !w.isActiveAndEnabled ||
                !r.isActiveAndEnabled || !p.GroundedNow || Net.NetLobby.InRoom) return;
            if ((p.transform.position - transform.position).sqrMagnitude > 25f)
            {
                Net.NetLobby.Toast("اقترب من بوغاتي عند العلامة 27 ، ‎-60");
                return;
            }
            driver = p;
            view = r;
            guns = w;
            ui = hud;
            entry = p.transform.position;
            gameObject.layer = 2;
            speed = 0f;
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

        void Update()
        {
            if (Net.NetLobby.InRoom)
            {
                Leave(true);
                if (transform.position != parked || transform.rotation != facing)
                    transform.SetPositionAndRotation(parked, facing);
                return;
            }
            if (driver == null) return;
            Vector2 stick = driver.joystick != null ? driver.joystick.Value : Vector2.zero;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            speed = Mathf.MoveTowards(speed, stick.y * (stick.y < 0 ? 6f : 16f), 12f * dt);
            var turn = Quaternion.AngleAxis(stick.x * Mathf.Clamp(speed * .25f, -1f, 1f) * 85f * dt, Vector3.up);
            var rot = turn * transform.rotation;
            Vector3 next = transform.position + turn * Forward * (speed * dt);
            var half = hull.size * .5f;
            half.y = Mathf.Max(.1f, half.y - .16f);
            if (Ground(next, out var hit) && !Physics.CheckBox(hit.point + rot * hull.center,
                half, rot, World, QueryTriggerInteraction.Ignore))
                transform.SetPositionAndRotation(hit.point, rot);
            else speed = 0f;
            driver.transform.position = transform.position;
        }

        void LateUpdate()
        {
            if (driver == null || view == null) return;
            Vector3 pivot = transform.position + Vector3.up * 1.7f;
            Vector3 offset = Vector3.up * 2f - Forward * 6f;
            float distance = offset.magnitude;
            if (Physics.SphereCast(pivot, .24f, offset.normalized, out var wall, distance,
                World, QueryTriggerInteraction.Ignore)) distance = Mathf.Max(.05f, wall.distance - .1f);
            view.cam.transform.SetPositionAndRotation(pivot + offset.normalized * distance, Quaternion.LookRotation(-offset));
        }

        internal void Leave(bool force)
        {
            if (driver == null) return;
            Vector3 side = Vector3.Cross(Vector3.up, Forward) * 2.2f;
            Vector3 exit = entry;
            bool clear = false;
            for (int i = 0; i < 2; i++)
            {
                if (!Ground(transform.position + (i == 0 ? side : -side), out var hit)) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .42f, hit.point + Vector3.up * 1.55f,
                    .38f, World, QueryTriggerInteraction.Ignore)) continue;
                exit = hit.point + Vector3.up * .05f;
                clear = true;
                break;
            }
            if (!clear && !force) { Net.NetLobby.Toast("حرّك السيارة لتوفير مكان للنزول"); return; }
            gameObject.layer = layer;
            driver.Teleport(exit);
            driver.enabled = true;
            guns.enabled = true;
            guns.ShowHolder(true);
            if (view.body != null) view.body.gameObject.SetActive(true);
            view.enabled = true;
            ui.DriveMode(false);
            driver = null;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
