using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        Button fleetUse, fleetReturn, fleetLaunch;
        Text fleetLabel, fleetTarget;
        RectTransform selection;
        int nearSlot=-1, displayedSlot=-1, displayedCount=-1, selectedBuilding=-1;
        bool navalMap;

        Button skipFlight;
        bool watchingStrike;
        int viewSerial;
        Vector3 originalEye, strikePoint, strikeContact;
        Quaternion originalRotation;
        float originalFov;

        internal int BeginStrikeView(Vector3 end)
        {
            if(watchingStrike || !rig || !rig.enabled || !rig.cam || !ws || !ws.enabled ||
                StationHere()!=0 || Time.timeScale<=0 || ws.Aiming) return 0;
            CancelGameplayInput();
            if(IslandMapOpen) SetIslandMap(false);
            var lens=rig.cam;
            originalEye=lens.transform.position;
            originalRotation=lens.transform.rotation;
            originalFov=lens.fieldOfView;
            strikeContact=strikePoint=end;
            watchingStrike=true;
            pc.BeginRemote(lens.transform);
            ws.enabled=false;
            rig.enabled=false;
            if(rig.body) rig.body.SetVisible(true);
            gameplay.alpha=0;
            gameplay.blocksRaycasts=gameplay.interactable=false;
            skipFlight.gameObject.SetActive(true);
            return ++viewSerial;
        }

        internal void SetStrikeContact(Vector3 point) => strikeContact=point;
        internal bool WatchingImpact(Vector3 point) => watchingStrike && (point-strikePoint).sqrMagnitude<.25f;
        internal Vector3 StrikeSurface(Vector3 point) => WatchingImpact(point) ? strikeContact : point;

        internal bool Following(int id) => watchingStrike && id==viewSerial;

        internal void TrackStrike(int id,Vector3 start,Vector3 missile,float t)
        {
            if(!Following(id)) return;
            var forward=Vector3.ProjectOnPlane(strikePoint-start,Vector3.up).normalized;
            var right=Vector3.Cross(Vector3.up,forward);
            float launch=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.22f,t));
            float arrival=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,1,t));
            Vector3 eye=missile + right*Mathf.Lerp(8,2,launch)
                -forward*(Mathf.Lerp(5,10,launch)+arrival*17)
                +Vector3.up*(Mathf.Lerp(2,4,launch)+arrival*39);
            eye.y=Mathf.Max(eye.y,IslandTerrainStreamer.MeshHeight(eye.x,eye.z)+5);
            var look=missile+Vector3.up*arrival*6;
            rig.cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look-eye,Vector3.up));
            rig.cam.fieldOfView=Mathf.Lerp(58,48,launch)+arrival*10;
        }

        internal void EndStrikeView()
        {
            if(!watchingStrike) return;
            watchingStrike=false;
            skipFlight.gameObject.SetActive(false);
            gameplay.alpha=SettingsOpen?0:1;
            gameplay.blocksRaycasts=gameplay.interactable=!SettingsOpen;
            bool alive=hp && !hp.IsDead;
            if(pc) pc.EndRemote(alive);
            if(ws) ws.enabled=alive;
            if(rig)
            {
                if(rig.cam)
                {
                    rig.cam.transform.SetPositionAndRotation(originalEye,originalRotation);
                    rig.cam.fieldOfView=originalFov;
                }
                rig.enabled=true;
                if(rig.body) rig.body.SetVisible(!rig.firstPerson);
            }
        }

        void BuildFleet()
        {
            skipFlight=PBtnAt(gameplay.transform.parent,"تخطي",new Vector2(1,0),
                new Vector2(-185,100),new Vector2(220,72),EndStrikeView,out _);
            skipFlight.gameObject.SetActive(false);
            fleetUse=PBtn(cv,"ركوب الحاملة",new Vector2(0,-250),new Vector2(480,68),UseStation,out _);
            fleetLabel=fleetUse.GetComponentInChildren<Text>();
            fleetReturn=PBtn(cv,"العودة للشاطئ",new Vector2(0,-332),new Vector2(330,65),LeaveShip,out _);
            fleetReturn.gameObject.SetActive(false);
            fleetUse.gameObject.SetActive(false);
            fleetLaunch=PBtn(islandMapPanel.transform,"إطلاق",new Vector2(0,-478),new Vector2(660,76),LaunchNaval,out _);
            fleetTarget=fleetLaunch.GetComponentInChildren<Text>(true);
            fleetLaunch.gameObject.SetActive(false);
            for(int i=0;i<Fleet.Points.Length;i++)
            {
                Vector3 p=i==0?Fleet.Pier:Fleet.Points[i];
                var dot=CreateMapDot("Fleet"+i,i==0?Color.cyan:new Color(1,.45f,.05f),13);
                dot.anchoredPosition=WorldToMap(p.x,p.z);
                dot.GetComponent<Image>().raycastTarget=false;
                Txt(Rt("Station",dot,MapCenter,MapCenter,new Vector2(0,13),new Vector2(80,14)),
                    i==0?"الحاملة":"دفاع "+i,10,Color.white).raycastTarget=false;
            }
            selection=CreateMapDot("SelectedBuilding",Color.green,14);
            selection.GetComponent<Image>().raycastTarget=false;
            selection.gameObject.SetActive(false);
        }

        int StationHere()
        {
            var f=Fleet.Live;
            if(!f || !pc || !pc.GroundedNow || !hp || hp.IsDead || pc.Dropping || pc.OnTransport ||
                flight || !pc.isActiveAndEnabled || TrainingCar.Instance || SettingsOpen) return -1;
            var p=pc.transform.position;
            if(f.built[0] && (p-Fleet.Pier).sqrMagnitude<100) return -2;
            for(int i=0;i<Fleet.Points.Length;i++)
                if(f.built[i] && (p-Fleet.Points[i]).sqrMagnitude<100) return i;
            return -1;
        }

        void UpdateFleet()
        {
            if(!fleetUse) return;
            if(navalMap && StationHere()!=0) SetIslandMap(false);
            nearSlot=CanUseGroundButton() && !ws.Aiming ? StationHere():-1;
            fleetUse.gameObject.SetActive(nearSlot!=-1);
            fleetReturn.gameObject.SetActive(nearSlot==0);
            if(nearSlot==-1) return;
            int left=nearSlot<0?0:Fleet.Live.rounds[nearSlot];
            fleetUse.interactable=nearSlot<0 || (left>0 && Time.time>=Fleet.Live.ready[nearSlot]);
            if(displayedSlot==nearSlot && displayedCount==left) return;
            displayedSlot=nearSlot;
            displayedCount=left;
            SetT(fleetLabel,nearSlot<0?"ركوب حاملة الطائرات":nearSlot==0?
                "خريطة الأقمار • "+left:"دفاع "+nearSlot+" • اعتراض • "+left);
        }

        void LeaveShip()
        {
            if(CanUseGroundButton() && StationHere()==0) pc.Teleport(Fleet.Pier+Vector3.up);
        }

        void UseStation()
        {
            if(!CanUseGroundButton() || nearSlot!=StationHere() || nearSlot==-1) return;
            if(nearSlot==-2)
            {
                CancelGameplayInput();
                pc.Teleport(Fleet.Points[0]+Vector3.up);
                Net.NetLobby.Toast("افتح خريطة الحاملة واختر مبنى ثم اضغط إطلاق");
                return;
            }
            if(nearSlot>0) { Net.NetLobby.FireStation((byte)nearSlot,0,ws); return; }
            navalMap=true;
            SetIslandMap(true);
            mapZoom.BuildingTap=PickBuilding;
            fleetLaunch.gameObject.SetActive(true);
            fleetLaunch.interactable=false;
            SetT(fleetTarget,"المس مبنى على الخريطة");
        }

        void PickBuilding(Vector2 point)
        {
            float best=30*30;
            selectedBuilding=-1;
            for(int i=0;i<GameBootstrap.Layout.Length;i++)
            {
                var b=GameBootstrap.Layout[i];
                Vector2 p=WorldToMap(b.x,b.z);
                float d=(point-p).sqrMagnitude;
                if(d>=best) continue;
                best=d;
                selectedBuilding=i;
                selection.anchoredPosition=p;
            }
            selection.gameObject.SetActive(selectedBuilding>=0);
            fleetLaunch.interactable=selectedBuilding>=0;
            SetT(fleetTarget,selectedBuilding<0?"المس مبنى على الخريطة":"إطلاق • المبنى "+(selectedBuilding+1));
        }

        void LaunchNaval()
        {
            if(!navalMap || selectedBuilding<0 || StationHere()!=0) return;
            Net.NetLobby.FireStation(0,(byte)selectedBuilding,ws);
            SetIslandMap(false);
        }

        void CloseFleetMap()
        {
            if(!navalMap) return;
            navalMap=false;
            selectedBuilding=-1;
            mapZoom.BuildingTap=null;
            selection.gameObject.SetActive(false);
            fleetLaunch.gameObject.SetActive(false);
        }
    }
}
