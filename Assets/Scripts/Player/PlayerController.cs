using UnityEngine;

namespace WarZone
{
    public enum Stance { Stand, Crouch, Prone }

    /// حركة اللاعب: مشي، جري، قفز، انحناء، انبطاح (CharacterController)
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public TouchJoystick joystick;
        public float walkSpeed = 3.8f, sprintSpeed = 6.6f, crouchSpeed = 2f, proneSpeed = 1f;
        public float jumpHeight = 1.1f, gravity = -22f;
        public float speedMultiplier = 1f;
        public Stance stance = Stance.Stand;
        public int JumpPresses;
        public bool GroundedNow;
        public bool sprinting;

        public Vector2 MoveInput { get; private set; }
        public bool IsMoving => MoveInput.sqrMagnitude > .01f;
        public bool Grounded => cc != null && cc.isGrounded;
        public float EyeHeight { get; private set; } = 1.65f;

        CharacterController cc;
        Vector3 hv; float vy, height = 1.8f, jumpBuffer, coyote;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.radius = .3f; cc.height = 1.8f; cc.center = new Vector3(0, .9f, 0);
            cc.stepOffset = .45f; cc.slopeLimit = 50f;
        }

        public void Jump()
        {
            JumpPresses++;
            if (stance != Stance.Stand) { stance = Stance.Stand; return; }
            jumpBuffer = .3f;
        }

        bool OnGround()
        {
            if (cc.isGrounded) return true;
            return Physics.Raycast(transform.position + Vector3.up * .15f, Vector3.down, .4f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        }
        public void ToggleCrouch() { stance = stance == Stance.Crouch ? Stance.Stand : Stance.Crouch; sprinting = false; }
        public void ToggleProne() { stance = stance == Stance.Prone ? Stance.Stand : Stance.Prone; sprinting = false; }
        public void ToggleSprint() { if (stance == Stance.Stand) sprinting = !sprinting; }

        public void Teleport(Vector3 p)
        {
            cc.enabled = false; transform.position = p; cc.enabled = true;
            hv = Vector3.zero; vy = 0; stance = Stance.Stand; sprinting = false;
        }

        void Update()
        {
            Vector2 inp = joystick != null ? joystick.Value : Vector2.zero;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (inp.sqrMagnitude < .0001f) inp = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (Input.GetKeyDown(KeyCode.Space)) Jump();
            if (Input.GetKeyDown(KeyCode.C)) ToggleCrouch();
            if (Input.GetKeyDown(KeyCode.Z)) ToggleProne();
            if (Input.GetKeyDown(KeyCode.LeftShift)) ToggleSprint();
#endif
            inp = Vector2.ClampMagnitude(inp, 1f);
            if (inp.magnitude < .12f) inp = Vector2.zero;
            MoveInput = inp;
            if (inp.y < .3f) sprinting = false;

            float speed = stance == Stance.Crouch ? crouchSpeed : stance == Stance.Prone ? proneSpeed : (sprinting ? sprintSpeed : walkSpeed);
            Vector3 wish = (transform.right * inp.x + transform.forward * inp.y) * speed * speedMultiplier;
            hv = Vector3.MoveTowards(hv, wish, (cc.isGrounded ? 30f : 8f) * Time.deltaTime);

            bool grounded = OnGround();
            GroundedNow = grounded;
            if (grounded) coyote = .15f; else coyote -= Time.deltaTime;
            if (grounded && vy < 0) vy = -2f;
            if (jumpBuffer > 0f && coyote > 0f)
            {
                vy = Mathf.Sqrt(jumpHeight * -2f * gravity);
                jumpBuffer = 0f; coyote = 0f;
            }
            else jumpBuffer = Mathf.Max(0f, jumpBuffer - Time.deltaTime);
            vy += gravity * Time.deltaTime;
            cc.Move((hv + Vector3.up * vy) * Time.deltaTime);

            float target = stance == Stance.Stand ? 1.8f : stance == Stance.Crouch ? 1.2f : .7f;
            height = Mathf.MoveTowards(height, target, 6f * Time.deltaTime);
            cc.height = height; cc.center = new Vector3(0, height / 2f, 0);
            EyeHeight = height - .15f;

            if (transform.position.y < -30f) Teleport(new Vector3(0, 1, -10));
        }
    }
}
