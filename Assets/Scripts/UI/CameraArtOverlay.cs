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
        internal static bool Draw(bool mini)
        {
            if(Event.current.type!=EventType.Repaint) return false;
            if(mini)
            {
                if(!triedCyan) { triedCyan=true; cyan=Resources.Load<Texture2D>("CameraArt/MiniDroneCyan"); }
            }
            else
            {
                if(!triedGreen) { triedGreen=true; green=Resources.Load<Texture2D>("CameraArt/WhiteDroneGreen"); }
            }
            Texture2D art=mini ? cyan : green;
            if(!art) return false;
            Color before=GUI.color;
            GUI.color=Color.white;
            CameraArtLayout.Size(Screen.width, Screen.height, (float)art.width/art.height, out float w, out float h);
            GUI.DrawTexture(new Rect((Screen.width-w)*.5f,(Screen.height-h)*.5f,w,h),art,ScaleMode.ScaleToFit,true);
            GUI.color=before;
            return true;
        }
    }
}
