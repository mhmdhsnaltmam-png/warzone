namespace WarZone
{
    internal static class RemotePresentation
    {
        internal static bool Body(bool alive,int mode,bool atCabin) =>
            alive && mode==0 && !atCabin;

        // Never derive visibility from Renderer.isVisible: it describes a previous
        // camera pass and cannot be true while a GameObject is disabled.
        internal static bool ShowHuman(bool current, bool alive, bool inCabin, bool onFoot,
            bool vehicleMode, bool validSeat) =>
            current && alive && !inCabin && !validSeat && (onFoot || vehicleMode);

        internal static bool Newer(uint incoming, uint previous) =>
            unchecked((int)(incoming - previous)) > 0;

        internal static bool AcceptState(uint round, uint epoch, uint sequence, uint previous) =>
            round == epoch && sequence != 0 && (previous == 0 || Newer(sequence, previous));

        internal static bool Passenger(bool linked, bool eligible, bool seatBit,
            uint motion, uint roster) =>
            linked && eligible && (motion == 0 || seatBit || Newer(roster, motion));

        // Do not flip backward locomotion to forward on a single packet gap.
        internal static bool HoldHeading(bool walking,float speed,float deltaSquared,float packetAge) =>
            walking && speed>.25f && deltaSquared<=.000001f && packetAge<.2f;
    }
}
