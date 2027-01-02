using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject bag;
        GameObject carExit;
        internal void DriveMode(bool active)
        {
            leftFireHeld = rightFireHeld = false;
            SetFlight(active);
            carExit.SetActive(active);
        }
        void EnterCar()
        {
            if (!flight && !hp.IsDead) TrainingCar.BoardNearest(pc, rig, ws, this);
        }
        internal void DriveCar(TrainingCar car)
        {
            if (!flight && !hp.IsDead && car != null) car.Enter(pc, rig, ws, this);
        }
        void ExitCar() { if (TrainingCar.Instance != null) TrainingCar.Instance.Leave(false); }
        Text[] bagLabels;
        Text supplies;
        ThrowableGrenade grenade;
        internal int InventoryDoses => doses;
        internal void RestoreSupplies(int medicine,int count)
        {
            doses=medicine;
            grenade.RestoreGrenadeCount(count);
            if(medicineCount) SetT(medicineCount,doses.ToString());
            RefreshBag();
        }
        Text grenadeChoice;
        internal bool AddGrenadesFromCrate(Health recipient)
        {
            if(!grenade || hp==null || hp!=recipient || hp.IsDead) return false;
            grenade.AddCrateGrenades();
            RefreshBag();
            return true;
        }

        void CycleGrenade()
        {
            grenade.Cycle();
            SetT(grenadeChoice,"قنبلة • " + grenade.Label);
        }

        void BuildBag()
        {
            grenade = pc.gameObject.AddComponent<ThrowableGrenade>();
            grenade.Init(ws);
            var panel = Stretch("Loadout", cv);
            bag = panel.gameObject;
            Img(panel, new Color(.025f, .05f, .07f, .96f), null, true);
            Vector2 center = new Vector2(.5f, .5f);
            supplies = Txt(Rt("Supplies", panel, center, center, new Vector2(0, 360),
                new Vector2(1120, 80)), "", 34, accent);
            bagLabels = new Text[WeaponStats.StandardCount];
            for (int i = 0; i < bagLabels.Length; i++)
            {
                int slot = i;
                Vector2 pos = new Vector2(i % 2 == 0 ? 280 : -280, 225 - 102 * (i / 2));
                var b = PBtn(panel, "Slot" + i, pos, new Vector2(520, 96), () =>
                {
                    if (ws == null || !ws.isActiveAndEnabled) return;
                    if (!ws.Available(slot)) { Net.NetLobby.Toast("اعثر عليه في صندوق"); return; }
                    ws.Select(slot);
                    bag.SetActive(false);
                }, out _);
                bagLabels[i] = b.GetComponentInChildren<Text>(true);
                bagLabels[i].resizeTextForBestFit = true;
                bagLabels[i].resizeTextMinSize = 18;
                bagLabels[i].resizeTextMaxSize = 32;
            }
            grenadeChoice = PBtn(panel,"قنبلة • " + grenade.Label,new Vector2(-280,-183),
                new Vector2(520,96),CycleGrenade,out _).GetComponentInChildren<Text>(true);
            grenadeChoice.resizeTextForBestFit=true;
            grenadeChoice.resizeTextMaxSize=32;
            PBtn(panel, "الأسلحة الخاصة", new Vector2(385, -335), new Vector2(345, 80), OpenRifles, out _);
            BuildRifles(panel);
            PBtn(panel, "الشنط", new Vector2(0, -335), new Vector2(300, 80), OpenBackpacks, out _);
            BuildBackpacks(panel);
            var packSoldier = pc.GetComponentInChildren<SoldierModel>(true);
            var pack = pc.gameObject.GetComponent<BackPack>();
            if (pack == null) pack = pc.gameObject.AddComponent<BackPack>();
            pack.Init(pc, packSoldier);
            PBtn(panel, "إغلاق", new Vector2(-385, -335), new Vector2(350, 80),
                () => bag.SetActive(false), out _);
            bag.SetActive(false);
        }

        void OpenBag()
        {
            if (flight || hp.IsDead || !ws.isActiveAndEnabled) return;
            leftFireHeld = rightFireHeld = false;
            ws.PressFire(false);
            CloseRifles();
            bag.SetActive(true);
            RefreshBag();
        }

        void RefreshBag()
        {
            if (bag == null || !bag.activeSelf) return;
            int totalAmmo=0;
            if(ws && ws.slots!=null)
                foreach(var slot in ws.slots)
                    if(slot!=null && slot.s!=null && slot.s.mag>0) totalAmmo+=Mathf.Max(0,slot.mag)+Mathf.Max(0,slot.reserve);
            SetT(supplies,"دواء "+doses+"    •    قنابل "+grenade.Count+"    •    ذخيرة "+totalAmmo+
                "\nالصحة "+Mathf.CeilToInt(hp.health)+"    •    الدرع "+Mathf.CeilToInt(hp.armor));
            for (int i = 0; i < bagLabels.Length; i++)
            {
                var item = ws.slots[i];
                if (item == null || item.s == null) continue;
                if (!ws.Available(i))
                {
                    SetT(bagLabels[i], item.s.nameAr + "   •   غير متاح");
                    bagLabels[i].color = Color.gray;
                    continue;
                }
                SetT(bagLabels[i], item.s.nameAr + "   " + item.mag + " / " + item.reserve);
                bagLabels[i].color = ws.index == i ? accent : Color.white;
            }
        }

        GameObject grenadeMenu;
        Text grenadeTitle;
        void OpenGrenades()
        {
            if(!grenade || !CanUseGroundButton()) return;
            if(!grenadeMenu)
            {
                var panel=Stretch("GrenadePicker",gameplay.transform);
                grenadeMenu=panel.gameObject;
                Img(panel,new Color(.01f,.035f,.07f,.8f),null,true);
                var center=new Vector2(.5f,.5f);
                grenadeTitle=Txt(Rt("Title",panel,center,center,new Vector2(0,197),
                    new Vector2(980,70)),"",36,accent);
                for(int i=0;i<ThrowableGrenade.Types;i++)
                {
                    int index=i;
                    var tile=PBtn(panel,ThrowableGrenade.NameOf(i),new Vector2((1.5f-i)*245,0),
                        new Vector2(230,280),()=>ChooseGrenade(index),out _);
                    var label=tile.GetComponentInChildren<Text>(true);
                    label.rectTransform.anchorMax=new Vector2(1,.28f);
                    label.resizeTextForBestFit=true;
                    label.resizeTextMaxSize=29;
                    var icon=Rt("Model",tile.transform,center,center,new Vector2(0,30),
                        new Vector2(174,174)).gameObject.AddComponent<RawImage>();
                    icon.texture=Resources.Load<Texture2D>(ThrowableGrenade.Icon(i));
                    icon.raycastTarget=false;
                    icon.enabled=icon.texture!=null;
                }
                PBtn(panel,"إغلاق",new Vector2(0,-210),new Vector2(275,78),
                    ()=>grenadeMenu.SetActive(false),out _);
            }
            CancelGameplayInput();
            if(moreRoot) moreRoot.SetActive(false);
            SetT(grenadeTitle,"اختر قنبلة للرمي  •  المتبقي " + grenade.Count);
            grenadeMenu.transform.SetAsLastSibling();
            grenadeMenu.SetActive(true);
        }

        void ChooseGrenade(int index)
        {
            if(!grenadeMenu.activeSelf) return;
            grenadeMenu.SetActive(false);
            if(!CanUseGroundButton()) return;
            grenade.Select(index);
            SetT(grenadeChoice,"قنبلة • " + grenade.Label);
            if(!grenade.BeginPreview(rig))
            {
                Net.NetLobby.Toast(grenade.Count==0?"نفدت القنابل":"لا يمكن الرمي الآن",1.5f);
                return;
            }
            if(!throwPanel)
            {
                var bottom=new Vector2(.5f,0f);
                var panel=Rt("ThrowHint",gameplay.transform,bottom,bottom,new Vector2(0,225),new Vector2(660,52));
                throwPanel=panel.gameObject;
                Img(panel,new Color(.015f,.025f,.04f,.65f),icePanel,false);
                Txt(Stretch("Hint",panel),"اضغط زر القنبلة ثم ارفع إصبعك",28,Color.white).raycastTarget=false;
            }
            grenadePrepared=true;
            grenadeHeld=false;
            throwPanel.SetActive(true);
        }

        GameObject throwPanel;
        bool grenadePrepared, grenadeHeld;

        void BindGrenadeButton(TouchButton button)
        {
            button.onDown=GrenadeButtonDown;
            button.onConfirmedUp=GrenadeButtonUp;
            button.onCanceled=CancelThrow;
        }

        void GrenadeButtonDown()
        {
            if(!grenadePrepared) { OpenGrenades(); return; }
            if(!grenade || !grenade.Previewing || !CanUseGroundButton()) { CancelThrow(); return; }
            grenadeHeld=true;
        }

        void GrenadeButtonUp()
        {
            // Selection, menu dismissal, focus loss and other cancelled
            // touches are not commits. Only a second deliberate release is.
            if(!grenadeHeld || !grenadePrepared) return;
            grenadeHeld=false;
            ThrowGrenade();
        }

        void CancelThrow()
        {
            grenadeHeld=grenadePrepared=false;
            if(throwPanel) throwPanel.SetActive(false);
            if(grenade) grenade.CancelPreview();
        }

        void ThrowGrenade()
        {
            if(!grenade || !grenade.Previewing || !CanUseGroundButton()) { CancelThrow(); return; }
            bool ok = grenade.TryThrow(rig);
            if(ok) CancelThrow();
            Net.NetLobby.Toast(ok ? "القنابل المتبقية " + grenade.Count :
                grenade.Count == 0 ? "نفدت القنابل" : "لا يمكن الرمي الآن", 1.5f);
        }
    }
}
