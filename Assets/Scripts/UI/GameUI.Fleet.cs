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

        Button defenceFire, defenceLock;
        Text lockLabel;
        RectTransform defencePad;
        Image defenceMarker;
        float stationYaw, stationPitch;
        ulong? lockedPilot;
        bool selecting;
        void RotateStation(Vector2 drag)
        {
            if(mountedSlot==0 || shotNumber>=0 || Screen.width<=0 || Screen.height<=0 ||
                Time.unscaledTime<requestUntil) return;
            var degrees=CameraRig.TouchDegrees(drag);
            stationYaw+=degrees.x;
            stationPitch=Mathf.Clamp(stationPitch+degrees.y,-89f,65f);
            lockedPilot=null;
            rig.cam.transform.rotation=Quaternion.Euler(stationPitch,stationYaw,0);
        }

        void SelectDrone()
        {
            if(mountedSlot==0 || shotNumber>=0 || Time.unscaledTime<requestUntil) return;
            if(lockedPilot.HasValue) lockedPilot=null;
            else selecting=true;
            RefreshDefence();
            selecting=false;
        }

        void BuildDefencePad()
        {
            defencePad=Stretch("StationView",gameplay.transform.parent);
            Img(defencePad,Color.clear,null,true);
            // Decorative screen art only; it has no input or state binding.
            StationDisplayArtwork.Create(defencePad,font);
            defencePad.gameObject.AddComponent<TouchButton>().BindLook(new LookGesture(),RotateStation,0f);
            var mid=new Vector2(.5f,.5f);
            var cross=Txt(Rt("Sight",defencePad,mid,mid,Vector2.zero,new Vector2(80,80)),"+",52,Color.white);
            cross.gameObject.AddComponent<Outline>().effectColor=Color.black;
            defenceMarker=Img(Rt("DroneMarker",defencePad,mid,mid,Vector2.zero,new Vector2(18,18)),Color.yellow);
            defenceMarker.rectTransform.localRotation=Quaternion.Euler(0,0,45);
            defenceMarker.gameObject.AddComponent<Outline>().effectColor=Color.black;
            defenceLock=PBtnAt(defencePad,"تحديد الهدف",new Vector2(1,0),new Vector2(-240,325),
                new Vector2(360,88),SelectDrone,out _);
            lockLabel=defenceLock.GetComponentInChildren<Text>(true);
            defencePad.gameObject.SetActive(false);
        }
        Text defenceStatus;
        int mountedSlot, shotNumber=-1;
        float requestUntil;
        internal bool AtDefence(int slot) => slot>0 && watchingStrike && mountedSlot==slot &&
            hp && !hp.IsDead && (pc.transform.position-Fleet.Points[slot]).sqrMagnitude<100;

        void MountDefence(int slot)
        {
            if(BeginStrikeView(Fleet.Points[slot],slot)==0) return;
            mountedSlot=slot;
            shotNumber=-1;
            requestUntil=0;
            var eye=Fleet.Points[slot]+Vector3.up*5;
            lockedPilot=null;
            stationYaw=pc.transform.eulerAngles.y;
            stationPitch=-8;
            rig.cam.transform.SetPositionAndRotation(eye,Quaternion.Euler(stationPitch,stationYaw,0));
            defencePad.gameObject.SetActive(true);
            rig.cam.fieldOfView=62;
            defenceFire.gameObject.SetActive(true);
            defenceStatus.gameObject.SetActive(true);
            SetT(skipFlight.GetComponentInChildren<Text>(true),"نزول");
            RefreshDefence();
        }

        void RefreshDefence()
        {
            if(mountedSlot==0 || shotNumber>=0) return;
            var f=Fleet.Live;
            if(!f || !rig || !rig.cam || !AtDefence(mountedSlot)) { EndStrikeView(); return; }
            int left=f.rounds[mountedSlot];
            var cam=rig.cam;
            Vector3 target=default;
            if(lockedPilot.HasValue && !Net.NetLobby.DronePosition(lockedPilot.Value,out target))
                lockedPilot=null;
            ulong candidate=default;
            bool found=lockedPilot.HasValue || Net.NetLobby.ViewDrone(cam,out candidate,out target);
            var delta=target-cam.transform.position;
            bool centered=found && Vector3.Dot(cam.transform.forward,delta.normalized)>.99f;
            if(selecting && centered) lockedPilot=candidate;
            bool locked=lockedPilot.HasValue;
            if(locked && delta.sqrMagnitude>.001f)
            {
                var rotation=Quaternion.LookRotation(delta);
                cam.transform.rotation=rotation;
                stationYaw=rotation.eulerAngles.y;
                stationPitch=Mathf.DeltaAngle(0,rotation.eulerAngles.x);
            }
            defenceMarker.gameObject.SetActive(found);
            if(found)
            {
                var local=cam.transform.InverseTransformDirection(delta);
                var xy=new Vector2(local.x,local.y);
                if(local.z<=0 && xy.sqrMagnitude<.0001f) xy=Vector2.right;
                float scale=Mathf.Max(.001f,local.z)*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad);
                var offset=new Vector2(xy.x/cam.aspect,xy.y)/scale;
                offset/=Mathf.Max(1f,Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.y))/.9f);
                var anchor=new Vector2(.5f,.5f)+offset*.5f;
                defenceMarker.rectTransform.anchorMin=defenceMarker.rectTransform.anchorMax=anchor;
                // Leave the actual aircraft visible below the marker.
            defenceMarker.rectTransform.anchoredPosition=Vector2.up*30f;
                defenceMarker.color=locked?Color.green:Color.yellow;
            }
            bool ready=Time.unscaledTime>=requestUntil;
            defenceLock.interactable=ready && (locked || centered);
            defenceFire.interactable=ready && locked && left>0 && Time.time>=f.ready[mountedSlot];
            int state=left+(locked?300:centered?200:found?100:0);
            if(displayedCount==state) return;
            displayedCount=state;
            SetT(lockLabel,locked?"إلغاء التحديد":"تحديد الهدف");
            string hint=locked?"تم تحديد المسيّرة":centered?"اضغط تحديد الهدف":
                found?"اسحب لتوسيط العلامة الصفراء":"بانتظار مسيّرة معادية";
            SetT(defenceStatus,hint+"  •  "+left+"/10");
        }

        void LaunchDefence()
        {
            if(!lockedPilot.HasValue || !AtDefence(mountedSlot) || !defenceFire.interactable || shotNumber>=0) return;
            requestUntil=Time.unscaledTime+2;
            defenceFire.interactable=false;
            Net.NetLobby.FireStation((byte)mountedSlot,0,ws,lockedPilot.Value);
        }

        internal int FollowDefence(int slot,int shot)
        {
            if(!AtDefence(slot) || shotNumber>=0) return 0;
            shotNumber=shot;
            defencePad.gameObject.SetActive(false);
            defenceFire.gameObject.SetActive(false);
            SetT(defenceStatus,"تتبّع حراري");
            SetT(skipFlight.GetComponentInChildren<Text>(true),"تخطي");
            return viewSerial;
        }

        internal void FollowBlack(int id,Vector3 start,Vector3 missile,Vector3 target,float t)
        {
            if(!Following(id)) return;
            Vector3 flat=Vector3.ProjectOnPlane(target-start,Vector3.up);
            Vector3 dir=flat.sqrMagnitude>.01f ? flat.normalized : Vector3.forward;
            var side=Vector3.Cross(Vector3.up,dir);
            float arrival=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,1,t));
            var eye=missile-dir*(9+arrival*8)+side*Mathf.Lerp(6,2,t)+Vector3.up*(3+arrival*4);
            eye.y=Mathf.Max(eye.y,IslandTerrainStreamer.MeshHeight(eye.x,eye.z)+5);
            // Keep the rocket in view during steep ascents and centre the impact on arrival.
            var look=Vector3.MoveTowards(missile,target,Mathf.Min(3f,Vector3.Distance(missile,target)*.5f));
            rig.cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look-eye));
            rig.cam.fieldOfView=Mathf.Lerp(58,43,arrival);
        }

        internal bool DefenceResult(int slot,int shot,Vector3 point,bool hit)
        {
            if(!watchingStrike || mountedSlot!=slot || shotNumber!=shot) return false;
            SetT(defenceStatus,hit?"تم اعتراض المسيّرة":"فُقد الهدف");
            if(hit)
            {
                FollowBlack(viewSerial,Fleet.Points[slot],point,point,1);
                Sfx.Play2D("uav_impact",1);
            }
            StartCoroutine(ReturnAfterImpact(viewSerial,hit?2.4f:.8f));
            return true;
        }

        System.Collections.IEnumerator ReturnAfterImpact(int id,float delay)
        {
            yield return new WaitForSeconds(delay);
            if(Following(id)) EndStrikeView();
        }

        Button skipFlight;
        bool watchingStrike;
        int viewSerial;
        Vector3 originalEye, strikePoint, strikeContact;
        Quaternion originalRotation;
        float originalFov;

        internal int BeginStrikeView(Vector3 end,int slot=0)
        {
            if(watchingStrike || !rig || !rig.enabled || !rig.cam || !ws || !ws.enabled ||
                StationHere()!=slot || Time.timeScale<=0 || ws.Aiming) return 0;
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
        internal bool WatchingImpact(Vector3 point) => watchingStrike && mountedSlot==0 && (point-strikePoint).sqrMagnitude<.25f;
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
            mountedSlot=0;
            lockedPilot=null;
            defencePad.gameObject.SetActive(false);
            shotNumber=-1;
            displayedSlot=displayedCount=-1;
            defenceFire.gameObject.SetActive(false);
            defenceStatus.gameObject.SetActive(false);
            SetT(skipFlight.GetComponentInChildren<Text>(true),"تخطي");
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
            BuildDefencePad();
            skipFlight=PBtnAt(gameplay.transform.parent,"تخطي",new Vector2(1,0),
                new Vector2(-185,100),new Vector2(220,72),EndStrikeView,out _);
            skipFlight.gameObject.SetActive(false);
            defenceFire=PBtnAt(gameplay.transform.parent,"إطلاق الصاروخ",new Vector2(1,0),
                new Vector2(-240,214),new Vector2(360,88),LaunchDefence,out _);
            defenceStatus=Txt(Rt("ThermalLock",gameplay.transform.parent,new Vector2(.5f,1),new Vector2(.5f,1),
                new Vector2(0,-100),new Vector2(840,75)),"",36,new Color(1,.68f,.23f));
            defenceStatus.raycastTarget=false;
            defenceFire.gameObject.SetActive(false);
            defenceStatus.gameObject.SetActive(false);
            fleetUse=PBtn(cv,"ركوب الحاملة",new Vector2(0,-250),new Vector2(480,68),UseStation,out _);
            fleetLabel=fleetUse.GetComponentInChildren<Text>();
            fleetReturn=PBtn(cv,"العودة للشاطئ",new Vector2(0,-332),new Vector2(330,65),LeaveShip,out _);
            fleetReturn.gameObject.SetActive(false);
            fleetUse.gameObject.SetActive(false);
            BuildCarrierArtwork();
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
            if(mountedSlot>0) { RefreshDefence(); return; }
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
                "خريطة الأقمار • "+left:"ركوب المنظومة "+nearSlot+" • "+left);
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
            if(nearSlot>0) { displayedCount=-1; MountDefence(nearSlot); return; }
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
