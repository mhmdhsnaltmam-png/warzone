// Selected baseline and candidate code run against the same synthetic floor and drag.
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using WarZone;

class Comparison
{
    // BASELINE_FILTER
    static void Invoke(object target, string name) =>
        target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);

    static void Run(int rate)
    {
        Time.deltaTime=1f/rate;
        var p=new PlayerController();
        p.controller=new CharacterController {transform=p.transform};
        p.joystick=new TouchJoystick {
            zone=new RectTransform(),baseRt=new RectTransform(),handle=new RectTransform()
        };
        Invoke(p,"Awake");
        var r=new CameraRig();
        r.Init(p,new SoldierModel(),new Camera());
        void Tick()
        {
#if !BEFORE
            Invoke(r,"Update");
#endif
            Invoke(p,"Update");
            Invoke(r,"LateUpdate");
        }
        Tick();
        var touch=new TouchButton();
#if BEFORE
        const string label="before";
        touch.onDrag=d=>r.AddLook(SoftDead(d));
#else
        const string label="after";
        touch.BindLook(new LookGesture(),r.AddLook,1.2f);
#endif
#if ROADMAP
        for(int i=0;i<rate;i++) Tick();
        Physics.jamb=.28f;
        Tick();
        float peak=0;
        for(int i=0;i<rate;i++)
        {
            Physics.jamb=i%2==0 ? float.PositiveInfinity : .28f;
            Tick();
            peak=Math.Max(peak,Math.Abs(r.cam.transform.position.x));
        }
        Physics.jamb=float.PositiveInfinity;
        for(int i=0;i<rate;i++) Tick();
        Console.WriteLine($"jamb_peak_x_m,{label},{rate},{peak:F6}");
#endif
        p.joystick.OnPointerDown(new PointerEventData {pointerId=1,position=new Vector2(100,400)});
        p.joystick.OnDrag(new PointerEventData {pointerId=1,position=new Vector2(100,510)});
        for(int i=0;i<rate;i++) Tick();
        float walk=p.transform.position.z;
        p.joystick.OnPointerUp(new PointerEventData {pointerId=1});
        for(int i=0;i<rate;i++) Tick();
        float stop=p.transform.position.z;
        var e=new PointerEventData {pointerId=2,position=new Vector2(600,500)};
        touch.OnPointerDown(e);
        for(int i=0;i<rate;i++)
        {
            e.delta=new Vector2(120f/rate,0);
            e.position=new Vector2(600+120f*(i+1)/rate,500);
            touch.OnDrag(e);
            Tick();
        }
        touch.OnPointerUp(e);
        float immediate=r.yaw;
        for(int i=0;i<rate;i++) Tick();
        Console.WriteLine($"{label},{rate},{walk:F6},{stop:F6},{immediate:F5},{r.yaw:F5}");
    }
    static void Main() { foreach(int rate in new[]{30,60,90,120}) Run(rate); }
}
