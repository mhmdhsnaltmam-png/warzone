namespace WarZone
{
    internal static class RemotePresentation
    {
        internal static bool Body(bool alive,int mode,bool atCabin) =>
            alive && mode==0 && !atCabin;

        // Do not flip backward locomotion to forward on a single packet gap.
        internal static bool HoldHeading(bool walking,float speed,float deltaSquared,float packetAge) =>
            walking && speed>.25f && deltaSquared<=.000001f && packetAge<.2f;
    }
}
