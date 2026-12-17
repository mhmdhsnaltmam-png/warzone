using UnityEngine;

namespace WarZone
{
    public enum Stance { Stand, Crouch, Prone }

    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public TouchJoystick joystick;

        [Header("Movement")]
        public float walkSpeed = 3.8f;
        public float sprintSpeed = 6.6f;
        public float crouchSpeed = 2f;
        public float proneSpeed = 1f;
        public float speedMultiplier = 1f;

        [Header("Movement Response")]
        public float groundAcceleration = 17f;
        public float groundDeceleration = 24f;
        public float airAcceleration = 7f;
        public float airDeceleration = 4f;

        [Header("Jump")]
        public float jumpHeight = 1.1f;
        public float gravity = -22f;
        public float jumpBufferTime = .22f;
        public float coyoteTime = .14f;

        public Stance stance = Stance.Stand;
        public int JumpPresses;
        public event System.Action Jumped;
        public bool GroundedNow;
        public bool sprinting;
        public float Peek { get; private set; }
        public bool SprintLocked { get; private set; }
        public bool AutoSprintLock { get; private set; }

        public void SetAutoSprintLock(bool enabled)
        {
            AutoSprintLock = enabled;
            if (!enabled) CancelSprintLock();
            PlayerPrefs.SetInt("auto_sprint_lock", enabled ? 1 : 0);
        }

        int gesture;
        float pushTime;
        bool lockConsumed;

        public void SetPeek(float side) => Peek = Mathf.Clamp(side, -1f, 1f);

        public void CancelSprintLock()
        {
            if (SprintLocked) sprinting = false;
            SprintLocked = false;
            pushTime = 0f;
            lockConsumed = true;
        }

        void ClearControls()
        {
            CancelSprintLock();
            sprinting = false;
            Peek = 0f;
        }

        void OnDisable() => ClearControls();
        void OnApplicationFocus(bool focused) { if (!focused) ClearControls(); }
        void OnApplicationPause(bool paused) { if (paused) ClearControls(); }

        Vector2 ReadMovement(float dt)
        {
            if (joystick == null || !joystick.isActiveAndEnabled || !joystick.GroundControls)
            {
                CancelSprintLock();
                return Vector2.zero;
            }
            if (!AutoSprintLock) return joystick.Value;
            if (gesture != joystick.Gesture)
            {
                CancelSprintLock();
                gesture = joystick.Gesture;
                lockConsumed = false;
            }
            Vector2 input = joystick.Value;
            if (SprintLocked && (!sprinting || stance != Stance.Stand || speedMultiplier < 1f ||
                (joystick.Held && input.y < .3f))) CancelSprintLock();
            if (!lockConsumed && joystick.Held && stance == Stance.Stand && speedMultiplier >= 1f && input.y >= .95f)
            {
                pushTime += dt;
                if (pushTime >= .2f)
                {
                    lockConsumed = true;
                    SprintLocked = sprinting = true;
                }
            }
            else pushTime = 0f;
            return SprintLocked && !joystick.Held ? Vector2.up : input;
        }

        public Vector2 MoveInput { get; private set; }
        public bool IsMoving => MoveInput.sqrMagnitude > .01f;
        public bool Grounded => cc != null && cc.isGrounded;
        public float HorizontalSpeed => cc != null ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f;
        public float EyeHeight { get; private set; } = 1.65f;

        CharacterController cc;
        Vector3 hv;
        float vy;
        float height = 1.8f;
        float jumpBuffer;
        float coyote;
        readonly Collider[] clearanceHits = new Collider[24];

        const float StandHeight = 1.8f;
        const float CrouchHeight = 1.2f;
        const float ProneHeight = .7f;

        void Awake()
        {
            AutoSprintLock = PlayerPrefs.GetInt("auto_sprint_lock", 0) == 1;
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

            bool wasEnabled = cc.enabled;
            cc.enabled = false;

            float r = Mathf.Max(.05f, cc.radius - .025f);
            Vector3 bottom = transform.position + Vector3.up * (r + .025f);
            Vector3 top = transform.position + Vector3.up * (targetHeight - r);

            int count = Physics.OverlapCapsuleNonAlloc(
                bottom, top, r, clearanceHits,
                ~(1 << 2), QueryTriggerInteraction.Ignore
            );

            bool clear = true;

            for (int i = 0; i < count; i++)
            {
                Collider hit = clearanceHits[i];
                if (hit == null) continue;

                Transform t = hit.transform;
                if (t == transform || t.IsChildOf(transform)) continue;

                clear = false;
                break;
            }

            cc.enabled = wasEnabled;
            return clear;
        }

        public void Jump()
        {
            JumpPresses++;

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

        bool OnGround()
        {
            if (cc.isGrounded) return true;

            return Physics.Raycast(
                transform.position + Vector3.up * .15f,
                Vector3.down,
                .4f,
                ~(1 << 2),
                QueryTriggerInteraction.Ignore
            );
        }

        public void ToggleCrouch()
        {
            Stance next = stance == Stance.Crouch
                ? Stance.Stand : Stance.Crouch;

            if (next == Stance.Stand && !CanFitHeight(StandHeight))
                return;

            stance = next;
            sprinting = false;
        }

        public void ToggleProne()
        {
            Stance next = stance == Stance.Prone
                ? Stance.Stand : Stance.Prone;

            if (next == Stance.Stand && !CanFitHeight(StandHeight))
                return;

            stance = next;
            sprinting = false;
        }

        public void ToggleSprint()
        {
            if (stance != Stance.Stand) return;
            bool enable = !sprinting;
            CancelSprintLock();
            sprinting = enable;
        }

        public void Teleport(Vector3 p)
        {
            ClearControls();
            cc.enabled = false;
            transform.position = p;
            cc.enabled = true;

            hv = Vector3.zero;
            vy = 0f;
            jumpBuffer = 0f;
            coyote = 0f;
            stance = Stance.Stand;
            sprinting = false;
            height = StandHeight;
            cc.height = height;
            cc.center = new Vector3(0, height * .5f, 0);
            EyeHeight = height - .15f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector2 inp = ReadMovement(dt);

#if ENABLE_LEGACY_INPUT_MANAGER
            if (inp.sqrMagnitude < .0001f)
                inp = new Vector2(
                    Input.GetAxisRaw("Horizontal"),
                    Input.GetAxisRaw("Vertical")
                );

            if (Input.GetKeyDown(KeyCode.LeftBracket)) SetPeek(-1f);
            if (Input.GetKeyDown(KeyCode.RightBracket)) SetPeek(1f);
            if (Input.GetKeyUp(KeyCode.LeftBracket) || Input.GetKeyUp(KeyCode.RightBracket))
                SetPeek(Input.GetKey(KeyCode.LeftBracket) ? -1f : Input.GetKey(KeyCode.RightBracket) ? 1f : 0f);
            if (Input.GetKeyDown(KeyCode.Space)) Jump();
            if (Input.GetKeyDown(KeyCode.C)) ToggleCrouch();
            if (Input.GetKeyDown(KeyCode.Z)) ToggleProne();
            if (Input.GetKeyDown(KeyCode.LeftShift)) ToggleSprint();
#endif

            inp = Vector2.ClampMagnitude(inp, 1f);
            // Squared dead-zone check avoids a square root on every movement frame.
            if (inp.sqrMagnitude < .0016f) inp = Vector2.zero;

            MoveInput = inp;

            if (stance != Stance.Stand || inp.y < .3f)
                sprinting = false;

            float speed;

            if (stance == Stance.Crouch)
                speed = crouchSpeed;
            else if (stance == Stance.Prone)
                speed = proneSpeed;
            else
                speed = sprinting ? sprintSpeed : walkSpeed;

            Vector3 wish =
                (transform.right * inp.x + transform.forward * inp.y)
                * speed * speedMultiplier;

            bool grounded = OnGround();
            GroundedNow = grounded;

            bool hasInput = inp.sqrMagnitude > .001f;
            bool accelerating = hasInput;

            float response;

            if (grounded)
                response = accelerating
                    ? groundAcceleration : groundDeceleration;
            else
                response = accelerating
                    ? airAcceleration : airDeceleration;

            hv = Vector3.MoveTowards(
                hv, wish, response * dt
            );

            if (grounded)
                coyote = coyoteTime;
            else
                coyote = Mathf.Max(0f, coyote - dt);

            if (grounded && vy < 0f)
                vy = -2f;

            if (jumpBuffer > 0f && coyote > 0f
                && stance == Stance.Stand)
            {
                vy = Mathf.Sqrt(jumpHeight * -2f * gravity);
                jumpBuffer = 0f;
                coyote = 0f;
                grounded = false;
                GroundedNow = false;

                Jumped?.Invoke();
            }
            else
            {
                jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);
            }

            vy += gravity * dt;

            cc.Move(
                (hv + Vector3.up * vy) * dt
            );

            float targetHeight =
                stance == Stance.Crouch ? CrouchHeight :
                stance == Stance.Prone ? ProneHeight :
                StandHeight;

            if (targetHeight > height && !CanFitHeight(targetHeight))
                targetHeight = height;

            float resizeSpeed = targetHeight < height ? 8f : 5f;
            height = Mathf.MoveTowards(
                height, targetHeight, resizeSpeed * dt
            );

            cc.height = height;
            cc.center = new Vector3(0f, height * .5f, 0f);
            EyeHeight = height - .15f;

            if (transform.position.y < -30f)
                Teleport(new Vector3(0, 1, -10));
        }
    }
}
