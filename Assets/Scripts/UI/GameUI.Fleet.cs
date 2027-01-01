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

        void BuildFleet()
        {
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
            if(nearSlot==-2) { pc.Teleport(Fleet.Points[0]+Vector3.up); return; }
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
