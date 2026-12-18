using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        AnimalCompanion animal;
        GameObject animalPanel;
        RawImage animalBadge;
        Text animalHint;
        readonly Texture2D[] animalIcons = new Texture2D[4];
        readonly Image[] animalFrames = new Image[4];
        static readonly string[] AnimalNames = { "بدون مرافق", "الأسد المدرّع", "النمر الأبيض", "الصقر" };

        void BuildCompanions()
        {
            animal = pc.gameObject.AddComponent<AnimalCompanion>();
            animal.Init(pc, rig, hp);
            var badge = Rt("Companions", safe, TopRightAnchor, TopRightAnchor, TRp(1390, 52), Vector2.one * (68f * K));
            Img(badge, new Color(.02f,.06f,.1f,.98f), circle, true);
            badge.gameObject.AddComponent<Button>().onClick.AddListener(OpenCompanions);
            flightHide.Add(badge.gameObject);
            animalBadge = Stretch("Animal", badge).gameObject.AddComponent<RawImage>();
            animalBadge.raycastTarget = false;
            Img(Stretch("Rim", badge), accent, ring);

            var panel = Stretch("AnimalMenu", cv);
            animalPanel = panel.gameObject;
            Img(panel, new Color(.008f,.018f,.035f,.92f), null, true);
            Txt(Rt("Heading", panel, MapCenter, MapCenter, new Vector2(0,295), new Vector2(800,75)),
                "اختر مرافقك", 50, Color.white);
            for (byte i = 1; i <= 3; i++) BuildAnimalCard(panel, i);
            animalBadge.texture = animalIcons[1];
            animalHint = Txt(Rt("Hint", panel, MapCenter, MapCenter, new Vector2(0,-165), new Vector2(1120,62)),
                "", 29, accent);
            PBtn(panel, "صوت المرافق", new Vector2(350,-270), new Vector2(310,85), AnimalCall, out _);
            PBtn(panel, AnimalNames[0], new Vector2(0,-270), new Vector2(310,85), () => ChooseAnimal(0), out _);
            PBtn(panel, "إغلاق", new Vector2(-350,-270), new Vector2(310,85), () => animalPanel.SetActive(false), out _);
            animalPanel.SetActive(false);
        }

        void BuildAnimalCard(RectTransform panel, byte id)
        {
            animalIcons[id] = Resources.Load<Texture2D>("Companions/" + CompanionRig.Name(id) + "Icon");
            var card = Rt(CompanionRig.Name(id), panel, MapCenter, MapCenter,
                new Vector2((2-id)*350f, 60), new Vector2(314,348));
            animalFrames[id] = Img(card, Color.white, icePanel, true);
            animalFrames[id].type = Image.Type.Sliced;
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = animalFrames[id];
            button.onClick.AddListener(() => ChooseAnimal(id));
            var portrait = Rt("Portrait", card, MapCenter, MapCenter, new Vector2(0,32), Vector2.one * 248f)
                .gameObject.AddComponent<RawImage>();
            portrait.texture = animalIcons[id];
            portrait.raycastTarget = false;
            Txt(Rt("Name", card, MapCenter, MapCenter, new Vector2(0,-127), new Vector2(300,58)),
                AnimalNames[id], 34, Color.white);
        }

        bool CanChooseAnimal() => animal && pc && hp && !hp.IsDead && !flight && !pc.Dropping &&
            !pc.OnTransport && !IslandMapOpen && !pausePanel.activeSelf && !bag.activeSelf;

        void OpenCompanions()
        {
            if (!CanChooseAnimal()) return;
            leftFireHeld = rightFireHeld = false;
            ws.PressFire(false);
            ws.SetAim(false);
            animalPanel.SetActive(true);
            for (int i = 1; i <= 3; i++)
                animalFrames[i].color = animal.Kind == i ? accent : Color.white;
            SetT(animalHint, animal.Kind == 0 ? "اختر الحيوان ليظهر بجانبك" : AnimalNames[animal.Kind]);
        }

        void ChooseAnimal(byte id)
        {
            if (!CanChooseAnimal()) return;
            if (!animal.Select(id)) { SetT(animalHint, "تعذر تحميل المرافق"); return; }
            animalBadge.texture = animalIcons[id == 0 ? 1 : id];
            animalPanel.SetActive(false);
        }

        void AnimalCall()
        {
            if (!CanChooseAnimal()) return;
            if (animal.Kind == 0) { SetT(animalHint, "اختر مرافقًا أولًا"); return; }
            if (animal.Call()) animalPanel.SetActive(false);
            else SetT(animalHint, "انتظر قليلًا قبل إعادة الصوت");
        }
    }
}
