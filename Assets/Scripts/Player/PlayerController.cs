using UnityEngine;

namespace WarZone
{
    public enum Stance { Stand, Crouch, Prone }

    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(20)]
    public class PlayerController : MonoBehaviour
    {
        public TouchJoystick joystick;

        [Header("Movement")]
        internal const float DefaultWalkSpeed = 4.5f, DefaultSprintSpeed = 7.8f;
        public float walkSpeed = DefaultWalkSpeed;
        public float sprintSpeed = DefaultSprintSpeed;
        public float crouchSpeed = 2f;
        public float proneSpeed = 1f;
        public float speedMultiplier = 1f;

        [Header("Movement Response")]
        public float groundAcceleration = 30f;
        public float groundDeceleration = 45f;
        public float airAcceleration = 7f;
        public float airDeceleration = 4f;

        [Header("Jump")]
        public float jumpHeight = 1.1f;
        public float gravity = -22f;
        public float jumpBufferTime = .22f;
        public float coyoteTime = .14f;

        public Stance stance = Stance.Stand;
        internal bool RescueDowned { get; private set; }
        internal void SetRescueDowned(bool active)
        {
            RescueDowned=active;
            if(active){stance=Stance.Prone;sprinting=false;jumpBuffer=0f;previousGesture=false;}
        }
        public int JumpPresses;
        public event System.Action Jumped;
        public bool GroundedNow;
        public bool sprinting;
        bool previousGesture;

        public Vector2 MoveInput { get; private set; }
        internal Vector2 TravelDirection
        {
            get
            {
                if (cc == null || !cc.enabled) return Vector2.zero;
                Vector3 local = transform.InverseTransformDirection(cc.velocity);
                return new Vector2(local.x, local.z);
            }
        }
        public bool IsMoving => MoveInput.sqrMagnitude > .01f;
        public bool Grounded => cc != null && cc.isGrounded;
        public float HorizontalSpeed
        {
            get
            {
                if (!cc || !cc.enabled || RemoteView) return 0f;
                Vector3 velocity = cc.velocity;
                return new Vector2(velocity.x,velocity.z).magnitude;
            }
        }
        public float EyeHeight { get; private set; } = 1.65f;

        CharacterController cc;
        Vector3 hv, previousWish;
        internal bool Rising => vy > 0f;
        float vy;
        bool chuteOpen, dropping;
        float deployBlend;
        ParachuteView canopy;
        internal bool ChuteOpen => chuteOpen;
        internal bool Dropping => dropping;
        internal float DropClearance { get; private set; } = float.PositiveInfinity;

        readonly DropAircraft transport = new DropAircraft(true);
        Vector3 cabinPosition;
        internal byte AircraftIndex => transport.Index;
        internal bool OnSharedFlight => OnTransport && sharedRoute;
        internal Vector3 CabinPosition => cabinPosition;
        internal bool TransportVisible => transport.Visible;
        internal int CabinSlot => Net.NetLobby.LocalCabinSlot;
        internal bool CanSwitchAircraft => OnTransport && (!sharedRoute || Net.NetLobby.RouteHost);

        internal void SwitchAircraft()
        {
            if (!CanSwitchAircraft) return;
            if (SelectAircraft((byte)((AircraftIndex + 1) % 3)) && sharedRoute)
                Net.NetLobby.PublishAircraft();
        }

        internal bool SelectAircraft(byte index)
        {
            bool visible = transport.Visible;
            if (!transport.Select(index, transform.parent)) return false;
            if (visible) transport.Place(cabinPosition);
            return true;
        }

        void OnDestroy() { transport.Clear(); }
        float routeTime, displayRouteTime;
        bool sharedRoute;
        internal const float RouteSeconds = 52f;
        internal bool OnTransport { get; private set; }

        internal void BoardTransport(bool shared = false)
        {
            if (!isActiveAndEnabled) return;
            float elapsed = shared ? Net.NetLobby.RouteElapsed : 0f;
            if (!SelectAircraft(AircraftIndex)) { StartDrop(new Vector3(0,0,-10)); return; }
            Teleport(RoutePoint(elapsed));
            routeTime=displayRouteTime=Mathf.Max(0f,elapsed);
            sharedRoute=shared;
            cabinPosition = transform.position;
            transport.Place(cabinPosition);
            OnTransport=dropping=true;
            GroundedNow=false;
            var weapon=GetComponent<WeaponSystem>();
            if (weapon) { weapon.SetAim(false); weapon.PressFire(false); }
        }

        const float TransitAltitude=410f;
        internal static bool AtCabin(Vector3 p) => Mathf.Abs(p.x)<.1f && Mathf.Abs(p.y-TransitAltitude)<.1f;
        static Vector3 RoutePoint(float t) =>
            new Vector3(0f,TransitAltitude,Mathf.Lerp(-1690f,1690f,t/RouteSeconds));

        void LeaveTransport()
        {
            OnTransport=false;
            transport.Hide();
        }

        internal void BailOut()
        {
            if (!OnTransport) return;
            if(OnSharedFlight && Net.NetLobby.CabinWaitingForPeers)
            { Net.NetLobby.Toast("انتظر دخول لاعب آخر للطائرة المشتركة"); return; }
            if(OnSharedFlight) cc.Move(CabinLayout.Seat(CabinSlot)*1.4f);
            OnTransport=false;
            vy=-6f;
            OpenChute();
        }

        internal void StartDrop(Vector3 landing)
        {
            if (!isActiveAndEnabled) return;
            Teleport(landing + Vector3.up * 145f);
            GroundedNow = false;
            dropping = true;
            vy = -6f;
        }

        internal void OpenChute()
        {
            if (OnTransport) { BailOut(); return; }
            if (chuteOpen) return;
            if (!isActiveAndEnabled || vy >= 0f ||
                Physics.Raycast(transform.position, Vector3.down, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                Net.NetLobby.Toast("افتح المظلة أثناء السقوط من ارتفاع");
                return;
            }
            if (canopy == null) canopy = gameObject.AddComponent<ParachuteView>();
            canopy.Show(true);
            chuteOpen = dropping = true;
        }

        void CloseChute()
        {
            LeaveTransport();
            if (canopy != null) canopy.Show(false);
            deployBlend = 0f;
            chuteOpen = dropping = false;
            DropClearance = float.PositiveInfinity;
        }
        GroundContactFx contacts;
        internal static Transform RemoteView { get; private set; }
        internal static Vector3 StreamAt(Transform body) => RemoteView ? RemoteView.position : body.position;

        internal void BeginRemote(Transform aircraft)
        {
            RemoteView = aircraft;
            sprinting = false;
            jumpBuffer = coyote = vy = 0f;
            hv = previousWish = Vector3.zero;
            MoveInput = Vector2.zero;
            previousGesture = false;
            if (joystick) joystick.ResetInput();
            enabled = false;
        }

        internal void EndRemote(bool alive)
        {
            RemoteView = null;
            if (joystick) joystick.ResetInput();
            enabled = alive;
        }

        void OnDisable() { contacts=default; CloseChute(); }
        float height = Phase1CharacterFactory.StandingHeight;
        float jumpBuffer;
        float coyote;
        readonly Collider[] clearanceHits = new Collider[24];

        const float StandHeight = Phase1CharacterFactory.StandingHeight;
        const float CrouchHeight = 1.2f;
        const float ProneHeight = .7f;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.radius = .3f;
            cc.height = StandHeight;
            cc.center = new Vector3(0, StandHeight * .5f, 0);
            cc.stepOffset = .35f;
            cc.slopeLimit = 50f;
            height = StandHeight;
            EyeHeight = height - .15f;
        }

        bool CanFitHeight(float targetHeight)
        {
            if (targetHeight <= height) return true;

            // The player layer is excluded below. Toggling the controller here
            // destroys the previous Move contact during each stand-up frame.
            float r = Mathf.Max(.05f, cc.radius - .025f);
            Vector3 bottom = transform.position + Vector3.up * (r + .025f);
            Vector3 top = transform.position + Vector3.up * (targetHeight - r);

            int count = Physics.OverlapCapsuleNonAlloc(
                bottom, top, r, clearanceHits,
                ~(1 << 2), QueryTriggerInteraction.Ignore
            );

            if (count == clearanceHits.Length) return false;

            for (int i = 0; i < count; i++)
            {
                Collider hit = clearanceHits[i];
                if (hit == null) continue;

                Transform t = hit.transform;
                if (t == transform || t.IsChildOf(transform)) continue;

                return false;
            }
            return true;
        }

        public void Jump()
        {
            if(RescueDowned)return;
            JumpPresses++;
            if (dropping) { OpenChute(); return; }

            if (stance != Stance.Stand)
            {
                if (CanFitHeight(StandHeight))
                {
                    stance = Stance.Stand;
                    sprinting = false;
                }
                return;
            }

            jumpBuffer = jumpBufferTime;
        }

        public void ToggleCrouch()
        {
            if (RescueDowned || dropping) return;
            Stance next = stance == Stance.Crouch
                ? Stance.Stand : Stance.Crouch;

            if (!CanFitHeight(next == Stance.Stand ? StandHeight : CrouchHeight))
                return;

            stance = next;
            sprinting = false;
        }

        public void ToggleProne()
        {
            if (RescueDowned || dropping) return;
            Stance next = stance == Stance.Prone
                ? Stance.Stand : Stance.Prone;

            if (next == Stance.Stand && !CanFitHeight(StandHeight))
                return;

            stance = next;
            sprinting = false;
        }

        public void ToggleSprint()
        {
            if (RescueDowned)return;
            if (stance == Stance.Stand)
                sprinting = !sprinting;
        }

        internal System.Func<Vector3,bool> RespawnReady;

        public void Teleport(Vector3 p)
        {
            RespawnReady = null;
            CloseChute();
            cc.enabled = false;
            contacts=default;
            transform.position = p;
            cc.enabled = true;

            hv = previousWish = Vector3.zero;
            GroundedNow = previousGesture = false;
            MoveInput = Vector2.zero;
            vy = 0f;
            jumpBuffer = 0f;
            coyote = 0f;
            stance = Stance.Stand;
            RescueDowned=false;
            sprinting = false;
            height = StandHeight;
            cc.height = height;
            cc.center = new Vector3(0, height * .5f, 0);
            EyeHeight = height - .15f;
        }

        // Only probe on a grounded jump request. The controller still resolves every contact.
        float AssistedJumpHeight(Vector3 wish)
        {
            if (wish.sqrMagnitude < 1f || height < StandHeight - .03f) return jumpHeight;
            Vector3 origin = transform.position;
            Vector3 direction = wish.normalized;
            int mask = ~((1 << 2) | (1 << EnemyAI.EnemyLayer));
            if (!Physics.Raycast(origin + Vector3.up * .8f, direction, out var face,
                    1.05f, mask, QueryTriggerInteraction.Ignore) || face.normal.y > .25f ||
                    face.rigidbody != null || face.transform.IsChildOf(transform)) return jumpHeight;
            Vector3 probe = origin + direction * (face.distance + .18f) + Vector3.up * 1.65f;
            if (!Physics.Raycast(probe, Vector3.down, out var top, 1f, mask, QueryTriggerInteraction.Ignore) ||
                    top.collider != face.collider || top.normal.y < .85f) return jumpHeight;
            float rise = top.point.y - origin.y;
            if (rise < jumpHeight - .1f || rise > 1.4f) return jumpHeight;
            Vector3 feet = top.point + Vector3.up * .06f;
            if (Physics.CheckCapsule(feet + Vector3.up * cc.radius,
                    feet + Vector3.up * (StandHeight - cc.radius), cc.radius, mask,
                    QueryTriggerInteraction.Ignore)) return jumpHeight;
            return Mathf.Max(jumpHeight, rise + .22f);
        }

        // Integrate velocity over the frame, including the exact instant we reach
        // the speed cap. Only the response curve is subdivided, so one Move still
        // supplies the entire frame's velocity and contacts to the animator.
        Vector3 IntegratePlanar(Vector3 wish, bool grounded, bool hasInput, float dt)
        {
            // Track a continuous ground turn along the arc, not at the final
            // heading for the whole frame. Starts, stops and reversals still
            // use the current stick immediately and keep the acceleration cap.
            Vector3 startWish = previousWish;
            previousWish = grounded ? wish : Vector3.zero;
            float wishSq = wish.sqrMagnitude;
            float wishSpeed = Mathf.Sqrt(wishSq);
            float changeSq = (wish-startWish).sqrMagnitude;
            bool turning = grounded && hasInput && changeSq > .0000001f &&
                Mathf.Abs(startWish.sqrMagnitude-wishSq)<.001f &&
                Vector3.Dot(startWish,wish)>.90f*wishSq;
            Vector3 endWish = wish;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 48);
            float step = dt / steps;
            Vector3 travel = Vector3.zero;
            for (int i = 0; i < steps; i++)
            {
                if (turning)
                    wish = i==steps-1 ? endWish :
                        Vector3.Lerp(startWish,endWish,(i+1f)/steps).normalized*wishSpeed;
                Vector3 delta = wish - hv;
                float difference = delta.magnitude;
                if (difference < .00001f)
                {
                    hv = wish;
                    if (!turning) return travel + wish * (dt - step * i);
                    travel += wish * step;
                    continue;
                }

                float speedSq = hv.sqrMagnitude;
                bool accelerating = hasInput && wishSq > speedSq;
                float response;
                if (dropping) response = Mathf.Lerp(18f, 11f, deployBlend);
                else if (!grounded) response = accelerating ? airAcceleration : airDeceleration;
                else if (!hasInput) response = groundDeceleration * 1.18f;
                else
                {
                    // At rest there is no heading to reverse. A one-tick turn boost
                    // here made the launch depend on the length of the first tick.
                    float turn = speedSq < .0001f ? 0f : 1f - Mathf.Clamp01(Vector3.Dot(hv, wish) /
                        Mathf.Max(.0001f, Mathf.Sqrt(speedSq) * wishSpeed));
                    float launch = 1f - Mathf.Clamp01(speedSq / 4f);
                    response = Mathf.Max(accelerating ? groundAcceleration : groundDeceleration,
                        groundAcceleration * (1f + .72f * turn + .21f * launch));
                }

                if (response * step >= difference)
                {
                    float ramp = difference / response;
                    travel += wish * step - delta * (.5f * (turning ? step : ramp));
                    hv = wish;
                }
                else
                {
                    Vector3 change = delta * (response * step / difference);
                    travel += (hv + change * .5f) * step;
                    hv += change;
                }
            }
            return travel;
        }

        // Only follow a walkable surface within one step of an existing contact.
        // Never promote a falling player to grounded based on a ray alone.
        float FollowStep(Vector3 travel, float vertical)
        {
            const float probe = .15f;
            Vector3 next = transform.position + travel + Vector3.up * probe;
            if (Physics.Raycast(next, Vector3.down, out var support, probe + cc.stepOffset,
                    ~(1 << 2), QueryTriggerInteraction.Ignore) &&
                support.normal.y >= Mathf.Cos(cc.slopeLimit * Mathf.Deg2Rad) &&
                support.rigidbody == null && support.distance > probe)
                return Mathf.Min(vertical, probe - support.distance - .01f);
            return vertical;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (RespawnReady != null)
            {
                if (!RespawnReady(transform.position)) return;
                RespawnReady = null;
#if UNITY_EDITOR || WZ_REVIEW
                IslandReview.EndRespawn();
#endif
            }

            if (OnTransport)
            {
                float clock=sharedRoute ? Net.NetLobby.RouteElapsed : -1f;
                routeTime=clock>=0f ? Mathf.Max(routeTime,clock) : routeTime+dt;
                // Keep the authority clock for the exit decision, but absorb small network clock corrections in presentation.
                displayRouteTime = sharedRoute && clock>=0f
                    ? CabinViewClock.Advance(displayRouteTime,clock,dt,Net.NetLobby.CabinWaitingForPeers)
                    : routeTime;
                Vector3 next=RoutePoint(displayRouteTime);
                // No physical colliders in the visual cabin: use one route origin for every passenger.
                cc.Move(next-transform.position);
                cabinPosition = next;
                transport.Place(next);
                if (routeTime>=RouteSeconds) BailOut();
                return;
            }
            if (transport.Visible)
            {
                float clock = sharedRoute ? Net.NetLobby.RouteElapsed : -1f;
                cabinPosition = clock >= 0f ? RoutePoint(clock) + Vector3.forward * (65f * Mathf.Max(0f, clock - RouteSeconds))
                    : cabinPosition + Vector3.forward * (65f * dt);
                if (clock < 0f ? (cabinPosition - transform.position).sqrMagnitude > 600f * 600f : clock > RouteSeconds + 10f)
                    transport.Hide();
                else transport.Place(cabinPosition);
            }
            if (RescueDowned){stance=Stance.Prone;sprinting=false;jumpBuffer=0f;}
            if (joystick) joystick.CheckViewport();
            Vector2 inp = joystick != null
                ? joystick.Value : Vector2.zero;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (inp.sqrMagnitude < .0001f)
                inp = new Vector2(
                    Input.GetAxisRaw("Horizontal"),
                    Input.GetAxisRaw("Vertical")
                );

            if (Input.GetKeyDown(KeyCode.Space)) Jump();
            if (Input.GetKeyDown(KeyCode.C)) ToggleCrouch();
            if (Input.GetKeyDown(KeyCode.Z)) ToggleProne();
            if (Input.GetKeyDown(KeyCode.LeftShift)) ToggleSprint();
#endif

            inp = Vector2.ClampMagnitude(inp, 1f);
            // Squared dead-zone check avoids a square root on every movement frame.
            if (inp.sqrMagnitude < .0144f) inp = Vector2.zero;
            else inp *= Mathf.SmoothStep(0f, 1f, (inp.sqrMagnitude - .0144f) / .0756f);

            MoveInput = inp;

            // Latch only an eligible forward gesture. An initially diagonal
            // drag must still reach sprint when it straightens without lifting.
            bool gesture = joystick != null && joystick.SprintGesture && inp.y > .72f &&
                speedMultiplier >= 1f && stance == Stance.Stand && !dropping;
            if (dropping || stance != Stance.Stand || inp.y < .12f)
                sprinting = false;
            else if (!previousGesture && gesture) sprinting = true;
            previousGesture = gesture;

            float speed;

            if (RescueDowned)
                speed = Mathf.Min(proneSpeed,1.2f);
            else if (stance == Stance.Crouch)
                speed = crouchSpeed;
            else if (stance == Stance.Prone)
                speed = proneSpeed;
            else
                speed = sprinting ? sprintSpeed : walkSpeed;

            if (dropping)
            {
                float above=transform.position.y-IslandTerrainStreamer.SampleHeight(transform.position.x,transform.position.z);
                // Brake early above a streamed roof or elevated surface as well as terrain.
                if(Physics.Raycast(transform.position,Vector3.down,out var dropGround,20f,~(1<<2),QueryTriggerInteraction.Ignore))
                    above=Mathf.Min(above,dropGround.distance);
                DropClearance = above;
                speed = Mathf.Lerp(16f,Mathf.Lerp(8f,33f,Mathf.InverseLerp(12f,75f,above)),deployBlend);
            }
            Vector3 wish =
                (transform.right * inp.x + transform.forward * inp.y)
                * speed * speedMultiplier;

            bool grounded = !dropping && vy <= 0f && (cc.isGrounded || GroundedNow);
            GroundedNow = grounded;

            Vector3 travel = IntegratePlanar(wish, grounded, inp.sqrMagnitude > .001f, dt);

            if (grounded)
                coyote = coyoteTime;
            else
                coyote = Mathf.Max(0f, coyote - dt);

            if (grounded && vy < 0f)
                vy = -2f;

            if (jumpBuffer > 0f && coyote > 0f
                && stance == Stance.Stand)
            {
                float lift = grounded ? AssistedJumpHeight(wish) : jumpHeight;
                vy = Mathf.Sqrt(lift * -2f * gravity);
                jumpBuffer = 0f;
                coyote = 0f;
                grounded = false;
                GroundedNow = false;

                Sfx.Play("fabric",transform.position,.15f,1.65f,.5f);
                Jumped?.Invoke();
            }
            else
            {
                jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);
            }

            if (dropping)
            {
                if (!chuteOpen)
                {
                    bool nearTerrain = DropClearance <= 55f;
                    if (nearTerrain || Physics.Raycast(transform.position, Vector3.down, 55f,
                        ~(1 << 2), QueryTriggerInteraction.Ignore)) OpenChute();
                }
                deployBlend = Mathf.MoveTowards(deployBlend, chuteOpen ? 1f : 0f, dt * 1.45f);
            }
            float displacement;
            if(dropping) displacement=DropDescent.Step(ref vy,gravity,DropDescent.Cap(deployBlend,DropClearance),dt);
            else
            {
                displacement=vy*dt+.5f*gravity*dt*dt;
                vy+=gravity*dt;
            }
            if (grounded && vy <= 0f && travel.sqrMagnitude > .000001f)
                displacement = FollowStep(travel, displacement);
            Vector3 before = transform.position;
            var flags = cc.Move(travel + Vector3.up * displacement);
            // A sustained push against a jamb used to store full forward momentum.
            // Remove only rejected horizontal motion after a grounded side contact.
            // Preserve tangential travel, successful step-ups and airborne steering.
            if (grounded && (flags & CollisionFlags.Sides) != 0 &&
                (flags & CollisionFlags.Below) != 0 && transform.position.y <= before.y + .005f)
            {
                Vector3 rejected = travel - (transform.position - before);
                rejected.y = 0f;
                float lost = rejected.sqrMagnitude;
                if (lost > .000001f && Vector3.Dot(travel, rejected) > 0f)
                {
                    float into = Vector3.Dot(hv, rejected);
                    if (into > 0f) hv -= rejected * Mathf.Min(into / lost, 1f / dt);
                }
            }
            if ((flags & CollisionFlags.Above) != 0 && vy > 0f) vy = 0f;
            GroundedNow = (flags & CollisionFlags.Below) != 0 && vy <= 0f;

            if (dropping && GroundedNow) CloseChute();
            if (stance == Stance.Prone) contacts=default;
            else contacts.Sample(transform.position,transform.right,!GroundedNow,stance==Stance.Crouch,false);
            float targetHeight =
                stance == Stance.Crouch ? CrouchHeight :
                stance == Stance.Prone ? ProneHeight :
                StandHeight;

            if (targetHeight > height && !CanFitHeight(targetHeight))
                targetHeight = height;

            if (targetHeight != height)
            {
                float resizeSpeed = targetHeight < height ? 8f : 5f;
                height = Mathf.MoveTowards(height, targetHeight, resizeSpeed * dt);
                cc.height = height;
                cc.center = new Vector3(0f, height * .5f, 0f);
                EyeHeight = height - .15f;
            }

            if (transform.position.y < -30f)
                Teleport(new Vector3(0, 1, -10));
        }
    }
}
