// Local deterministic regression replay. No dependency on a CI runner or Unity project import.
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using WarZone;

class Replay
{
    static int assertions;
    static void Check(bool pass, string name)
    {
        if (!pass) throw new Exception(name);
        assertions++;
    }
    static void Near(float a, float b, string name, float tolerance = .001f) =>
        Check(Math.Abs(a-b) <= tolerance, $"{name} {a} vs {b}");
    static void Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target,args);

    static PointerEventData Point(int id, float x, float y=500f) =>
        new PointerEventData { pointerId=id, position=new Vector2(x,y) };

    class World
    {
        public PlayerController player = new PlayerController();
        public CameraRig rig = new CameraRig();
        public WeaponSystem weapon = new WeaponSystem();
        public TouchJoystick stick = new TouchJoystick {
            zone=new RectTransform(), baseRt=new RectTransform(), handle=new RectTransform()
        };

        public World(int hz)
        {
            Time.deltaTime=1f/hz;
            Physics.floor=0; Physics.wall=float.PositiveInfinity; Physics.ceiling=false;
            player.controller=new CharacterController {transform=player.transform};
            player.joystick=stick;
            Call(player,"Awake");
            rig.Init(player,new SoldierModel(),new Camera());
            rig.BindCombat(weapon);
            Step();
        }
        public void Step()
        {
            Call(rig,"Update");
            Call(player,"Update");
            Call(rig,"LateUpdate");
        }
        public float Distance => (rig.cam.transform.position - player.transform.position -
            Vector3.up * player.EyeHeight).magnitude;
        public void Forward()
        {
            stick.OnPointerDown(Point(1,150));
            stick.OnDrag(Point(1,150,610));
        }
    }

    static float Drag(int events, int hz, float slop)
    {
        var w=new World(hz);
        var pad=new TouchButton();
        pad.BindLook(new LookGesture(), w.rig.AddLook, slop);
        pad.OnPointerDown(Point(2,100));
        var input=Point(2,100);
        pad.OnInitializePotentialDrag(input);
        Check(!input.useDragThreshold,"EventSystem threshold");
        for (int i=1,n=1; i<=hz; i++)
        {
            for (; n*hz<=i*events; n++) pad.OnDrag(Point(2,100+1800f*n/events));
            w.Step();
        }
        pad.OnPointerUp(Point(2,1900));
        float end=w.rig.yaw;
        w.Step();
        Near(w.rig.yaw,end,"drift after release");
        Near(end,(1800f-slop)*.2f,"integrated look",.002f);
        return end;
    }

    static void Touch()
    {
        var w=new World(60);
        var g=new LookGesture();
        var pad=new TouchButton();
        var fire=new TouchButton();
        int press=0,release=0;
        fire.onDown=()=>press++;
        fire.onUp=()=>release++;
        pad.BindLook(g,w.rig.LookPad,0);
        fire.BindLook(g,w.rig.AddLook,1.2f);
        w.Forward();
        fire.OnPointerDown(Point(3,800));
        pad.OnPointerDown(Point(2,200));
        fire.OnDrag(Point(3,1200));
        pad.OnPointerDown(Point(5,500));
        pad.OnDrag(Point(5,800));
        pad.OnDrag(Point(2,650));
        w.stick.OnDrag(Point(2,700));
        w.Step();
        Near(w.rig.yaw,90,"single look owner");
        Check(w.player.transform.position.x>0 && Math.Abs(w.player.transform.position.z)<.0001f,"same-tick heading");
        pad.OnPointerUp(Point(2,650));
        pad.OnDrag(Point(5,950));
        fire.OnDrag(Point(3,1400));
        w.Step();
        Near(w.rig.yaw,90,"no drag theft");
        pad.OnCancel(null);
        fire.OnCancel(null);
        Check(press==1 && release==1,"held fire released once");
        pad.OnPointerDown(Point(6,100));
        pad.OnDrag(Point(6,-5));
        pad.OnDrag(Point(6,900));
        w.Step();
        Near(w.rig.yaw,90,"edge re-entry");
        pad.OnPointerUp(Point(6,900));
        pad.OnPointerDown(Point(7,100));
        pad.OnDrag(Point(7,101));
        Call(w.rig,"OnApplicationFocus",false);
        Call(pad,"OnApplicationFocus",false);
        Call(w.stick,"OnApplicationPause",true);
        pad.OnDrag(Point(7,400));
        w.Step();
        Near(w.rig.yaw,90,"focus reset");
        Near(w.stick.Value.magnitude,0,"joystick reset");
        fire.OnPointerDown(Point(8,100));
        for(int i=1;i<=480;i++) fire.OnDrag(Point(8,100+i*.25f));
        w.Step();
        Near(w.rig.yaw,113.76f,"subpixel drags");
    }

    static void Camera(int hz)
    {
        var w=new World(hz);
        float rest=w.Distance;
        for(int i=0;i<hz;i++) w.Step();
        Near(w.Distance,rest,"stationary");
        Physics.wall=.6f;
        w.Step();
        Check(w.Distance<=.6f && !w.rig.body.BodyVisible,"contact and hide body");
        Physics.wall=float.PositiveInfinity;
        w.Step();
        Near(w.Distance,.575f,"release hold");
        for(int i=0;i<hz*2;i++)
        {
            float old=w.Distance;
            w.Step();
            Check(w.Distance>=old-.0001f && w.Distance<=rest+.0001f,"recovery bounded");
        }
        Near(w.Distance,rest,"recovered");
        w.weapon.HasMountedHolo=true;
        for(int i=0;i<4;i++)
        {
            w.rig.SetAim(true,45,Optic.Holo);
            for(int n=0;n<hz/3;n++)
            {
                float old=w.Distance;
                w.Step();
                Check(w.Distance<=old+.0001f,"ADS approach");
                if (w.Distance<.96f) Check(!w.rig.body.BodyVisible,"hair on entry");
            }
            Near(w.Distance,0,"eye locked");
            w.rig.SetAim(false,45,Optic.Holo);
            for(int n=0;n<hz/3;n++)
            {
                float old=w.Distance;
                w.Step();
                Check(w.Distance>=old-.0001f,"ADS release");
                if (w.Distance<=1.14f) Check(!w.rig.body.BodyVisible,"hair on exit");
            }
            Check(w.rig.body.BodyVisible,"restore body");
            Near(w.Distance,rest,"ADS release complete");
        }
        w.rig.SetAim(true,45,Optic.Holo);
        Time.deltaTime=.382f;
        w.Step();
        Check(w.Distance>0 && w.Distance<rest,"do not skip eye transition on a stall");
        w.rig.SetAim(false,45,Optic.Holo);
        Time.deltaTime=1f/hz;
        for(int i=0;i<hz;i++) w.Step();
        w.rig.ToggleView();
        w.Step();
        Check(w.Distance>0 && w.Distance<rest,"first person transition");
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.Distance,0,"first person");
        w.rig.ToggleView();
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.Distance,rest,"third person");
        Physics.inside=true;
        w.Step();
        Near(w.Distance,0,"cannot cast through initial overlap");
        Physics.inside=false;
        var frame=new TraversalFrame();
        for(int i=0;i<hz*4;i++) frame.Tick(1f/hz,false,true,8,22-5.5f*i/hz);
        Check(frame.Flight<.06f,"anticipatory landing");
        Console.WriteLine($"camera {hz} Hz, flight weight at touchdown {frame.Flight:F5}, rest {rest:F4} m");
    }

    static void Motion(int hz)
    {
        var w=new World(hz);
        w.Forward();
        for(int i=0;i<hz;i++) w.Step();
        float walk=w.player.transform.position.z;
        w.stick.OnPointerUp(Point(1,150));
        for(int i=0;i<hz;i++) w.Step();
        float stop=w.player.transform.position.z;
        float peak=0;
        w.player.Jump();
        for(int i=0;i<hz;i++)
        {
            w.Step();
            peak=Math.Max(peak,w.player.transform.position.y);
        }
        Console.WriteLine($"motion {hz} Hz, walk 1s {walk:F6}, stop {stop:F6}, jump peak {peak:F5} m");
    }

    static void Main()
    {
        Touch();
        foreach(int hz in new[]{30,60,90,120})
        {
            foreach(int events in new[]{30,60,90,120,240})
            {
                Drag(events,hz,0);
                Drag(events,hz,1.2f);
            }
            Camera(hz);
            Motion(hz);
        }
        Console.WriteLine($"PASS {assertions} assertions. Synthetic replay only.");
    }
}
