using UnityEngine;

namespace WarZone
{
    // The first-person sleeves share the humanoid skeleton. Restore both
    // shoulder origins before the next animation pass or a view/outfit change.
    internal sealed class FirstPersonViewFix
    {
        Transform right, left;
        Vector3 originalRight, originalLeft;

        internal void Place(Transform camera, Transform rightArm, Transform leftArm,
            Vector3 rightWrist, Vector3 leftWrist, PowerHands hands)
        {
            Restore();
            right = rightArm;
            left = leftArm;
            originalRight = right.localPosition;
            originalLeft = left.localPosition;
            Vector3 centre = camera.position - camera.up * .22f - camera.forward * .06f;
            Vector3 side = camera.right * .18f;
            right.position = Vector3.MoveTowards(rightWrist, centre + side, hands.RightReach);
            left.position = Vector3.MoveTowards(leftWrist, centre - side, hands.LeftReach);
        }

        internal void Restore()
        {
            if (right) right.localPosition = originalRight;
            if (left) left.localPosition = originalLeft;
            right = left = null;
        }
    }
}
