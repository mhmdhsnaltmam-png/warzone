using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        RectTransform friendMapDot,friendMiniDot,friendHud,friendArrow;
        Text friendHudLabel,friendMapLabel;
        Button shareLocation,stopLocation,shareMapNote;
        RectTransform sharedNoteDot;
        bool choosingMapNote;
        string lastFriendLabel;

        void BuildTeamLocationUi(Transform panel)
        {
            Color gold=new Color(1f,.78f,.22f,1f);
            shareLocation=PBtnAt(panel,"أرسل موقعي",new Vector2(.5f,0f),new Vector2(-232f,95f),
                new Vector2(220f,44f),Net.NetLobby.ShareGameLocation,out _);
            shareMapNote=PBtnAt(panel,"أرسل علامة",new Vector2(.5f,0f),new Vector2(0f,95f),
                new Vector2(220f,44f),ChooseMapNote,out _);
            stopLocation=PBtnAt(panel,"مسح العلامات",new Vector2(.5f,0f),new Vector2(232f,95f),
                new Vector2(220f,44f),ClearLocationMarks,out _);
            mapZoom.NoteTap=OnMapNoteTap;
            sharedNoteDot=CreateMapDot("OrdinaryMapNote",new Color(.28f,.96f,1f),20f);
            Img(Rt("NoteRing",sharedNoteDot,MapCenter,MapCenter,Vector2.zero,Vector2.one*33f),
                new Color(.28f,.96f,1f),ring,false);
            Txt(Rt("NoteLabel",sharedNoteDot,MapCenter,MapCenter,new Vector2(0,24),new Vector2(160,30)),
                "علامة الفريق",19,Color.white).raycastTarget=false;
            sharedNoteDot.gameObject.SetActive(false);

            friendMapDot=CreateMapDot("SharedFriendLocation",gold,19f);
            Img(Rt("FriendRing",friendMapDot,MapCenter,MapCenter,Vector2.zero,Vector2.one*31f),
                new Color(1f,.8f,.28f,.87f),ring,false);
            friendMapLabel=Txt(Rt("FriendDistance",friendMapDot,MapCenter,MapCenter,
                new Vector2(0,27),new Vector2(220,35)),"",19,gold);
            friendMapLabel.raycastTarget=false;
            friendMapDot.gameObject.SetActive(false);

            friendMiniDot=Rt("SharedFriendMini",miniMapPlayer.parent,MapCenter,MapCenter,
                Vector2.zero,Vector2.one*13f);
            Img(friendMiniDot,gold,ring,false);
            friendMiniDot.gameObject.SetActive(false);

            friendHud=Rt("FriendLocationHud",safe,new Vector2(.5f,1f),new Vector2(.5f,1f),
                new Vector2(0,-112f),new Vector2(320,56));
            Img(friendHud,new Color(.015f,.04f,.06f,.84f),icePanel,false);
            friendArrow=Rt("FriendDirection",friendHud,MapCenter,MapCenter,
                new Vector2(-132f,0),Vector2.one*33f);
            Img(friendArrow,gold,mapArrow,false);
            friendHudLabel=Txt(Rt("FriendRange",friendHud,MapCenter,MapCenter,
                new Vector2(15f,0),new Vector2(258,56)),"",24,gold);
            friendHudLabel.raycastTarget=false;
            friendHud.gameObject.SetActive(false);
        }

        void ChooseMapNote()
        {
            if(navalMap || !islandMapPanel || !islandMapPanel.activeSelf || !Net.NetLobby.CanShareGameLocation) return;
            choosingMapNote=true;
            Net.NetLobby.Toast("اضغط المكان على خريطة الجزيرة لإرسال العلامة",3f);
        }

        bool OnMapNoteTap(Vector2 local)
        {
            if(!choosingMapNote) return false;
            choosingMapNote=false;
            if(navalMap || !islandMapPanel || !islandMapPanel.activeSelf) return true;
            Rect bounds=islandMapFrame.rect;
            if(!bounds.Contains(local)) return true;
            // Display-only annotation. Do not convert into world/vehicle data.
            Vector2 fraction=new Vector2(Mathf.InverseLerp(bounds.xMin,bounds.xMax,local.x),
                Mathf.InverseLerp(bounds.yMin,bounds.yMax,local.y));
            Net.NetLobby.ShareMapNote(fraction);
            return true;
        }

        void ClearLocationMarks()
        {
            choosingMapNote=false;
            Net.NetLobby.CancelGameLocation();
            Net.NetLobby.ClearMapNote();
        }

        void UpdateTeamLocationUi()
        {
            if(!friendHud || !pc) return;
            bool active=Net.NetLobby.TryFollowedGameLocation(out var point,out bool fresh);
            bool mapOpen=islandMapPanel && islandMapPanel.activeSelf;
            bool mapButtons=Net.NetLobby.InRoom && !navalMap;
            if(!mapOpen || navalMap) choosingMapNote=false;
            bool hasNote=Net.NetLobby.TryMapNote(out var fraction);
            if(sharedNoteDot)
            {
                sharedNoteDot.gameObject.SetActive(hasNote && mapOpen && !navalMap);
                if(hasNote)
                {
                    Rect bounds=islandMapFrame.rect;
                    sharedNoteDot.anchoredPosition=new Vector2(Mathf.Lerp(bounds.xMin,bounds.xMax,fraction.x),
                        Mathf.Lerp(bounds.yMin,bounds.yMax,fraction.y));
                }
            }
            if(shareMapNote)
            {
                shareMapNote.gameObject.SetActive(mapButtons);
                shareMapNote.interactable=Net.NetLobby.CanShareGameLocation;
            }
            if(shareLocation)
            {
                shareLocation.gameObject.SetActive(mapButtons);
                shareLocation.interactable=Net.NetLobby.CanShareGameLocation;
            }
            if(stopLocation)
            {
                stopLocation.gameObject.SetActive(mapButtons);
                stopLocation.interactable=active || hasNote || choosingMapNote;
            }
            friendMapDot.gameObject.SetActive(active && mapOpen && !navalMap);
            friendMiniDot.gameObject.SetActive(active && !mapOpen);
            friendHud.gameObject.SetActive(active && !mapOpen && hp && !hp.IsDead && !SettingsOpen &&
                (!bag || !bag.activeSelf));
            if(!active) { lastFriendLabel=null; return; }

            Vector3 delta=point-pc.transform.position;
            float distance=new Vector2(delta.x,delta.z).magnitude;
            string label=(!fresh?"آخر موقع":distance<=3f && Mathf.Abs(delta.y)<=2f?"وصلت إلى زميلك":"زميلك")+
                "  "+Mathf.RoundToInt(distance)+" م";
            if(Mathf.Abs(delta.y)>3f && distance<80f)
                label+="  "+(delta.y>0?"أعلى":"أسفل")+" "+Mathf.RoundToInt(Mathf.Abs(delta.y))+" م";
            if(label!=lastFriendLabel)
            {
                lastFriendLabel=label;
                SetT(friendHudLabel,label);
                SetT(friendMapLabel,label);
            }

            friendMapDot.anchoredPosition=WorldToMap(point.x,point.z);
            float mapHeading=boardingHud ? rig.yaw : pc.transform.eulerAngles.y;
            Vector3 mapRelative=Quaternion.Euler(0,-mapHeading,0)*delta;
            Vector2 mini=new Vector2(mapRelative.x,mapRelative.z)*MiniScale;
            float edge=Mathf.Min(miniMapRoot.rect.width,miniMapRoot.rect.height)*.38f;
            friendMiniDot.anchoredPosition=Vector2.ClampMagnitude(mini,edge);

            float cameraYaw=rig && rig.cam ? rig.cam.transform.eulerAngles.y : pc.transform.eulerAngles.y;
            Vector3 relative=Quaternion.Euler(0,-cameraYaw,0)*delta;
            float angle=relative.sqrMagnitude>.0001f?Mathf.Atan2(relative.x,relative.z)*Mathf.Rad2Deg:0f;
            friendArrow.localRotation=Quaternion.Euler(0,0,-angle);
        }
    }
}
