using UnityEngine;

namespace WarZone
{
    // Decorative camera artwork for the fictional game, not an input surface.
    // Load one compressed texture on demand, draw only during repaint, and keep
    // the source art's aspect ratio on wide mobile screens.
    static class CameraArtOverlay
    {
        static Texture2D green, cyan;
        static bool triedGreen, triedCyan;
        internal static void Draw(bool mini)
        {
            if(Event.current.type!=EventType.Repaint) return;
            if(mini)
            {
                if(!triedCyan) { triedCyan=true; cyan=Resources.Load<Texture2D>("CameraArt/MiniDroneCyan"); }
            }
            else
            {
                if(!triedGreen) { triedGreen=true; green=Resources.Load<Texture2D>("CameraArt/WhiteDroneGreen"); }
            }
            Texture2D art=mini ? cyan : green;
            if(!art) return;
            Color before=GUI.color;
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),art,ScaleMode.ScaleToFit,true);
            GUI.color=before;
        }
    }
}
