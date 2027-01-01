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
        Text grenadeChoice;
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
            SetT(supplies, "دواء " + doses + "    •    قنابل " + grenade.Count + "    •    الصحة " +
                Mathf.CeilToInt(hp.health) + "    •    الدرع " + Mathf.CeilToInt(hp.armor));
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

        void ThrowGrenade()
        {
            if (grenade == null || flight || hp.IsDead) return;
            bool ok = grenade.TryThrow(rig);
            Net.NetLobby.Toast(ok ? "القنابل المتبقية " + grenade.Count :
                grenade.Count == 0 ? "نفدت القنابل" : "لا يمكن الرمي الآن", 1.5f);
        }
    }
}
