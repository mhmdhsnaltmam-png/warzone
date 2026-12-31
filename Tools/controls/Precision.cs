using System;
using UnityEngine;
using WarZone;

partial class Replay
{
    static void Precision(bool verify)
    {
        foreach (int hz in new[]{30,60,120})
        {
            foreach (var (width,height) in new[]{(2200,1000),(1600,720),(2340,1080),(3120,1440),(1920,1080)})
            {
                Screen.width=width; Screen.height=height;
                foreach(int samples in new[]{1,12,240})
                {
                    var w=new World(hz);
                    var pad=new TouchButton();
                    pad.BindLook(new LookGesture(),w.rig.AddLook,0);
                    pad.OnPointerDown(Point(5,.05f*width,.5f*height));
                    for(int i=1,k=1;i<=hz;i++)
                    {
                        while(k*hz<=samples*i)
                        {
                            pad.OnDrag(Point(5,width*(.05f+360f/440f*k/samples),height*(.5f-.15f*k/samples)));
                            k++;
                        }
                        w.Step();
                    }
                    if(samples==240) Console.WriteLine($"swipe {hz} {width}x{height} yaw={w.rig.yaw:F4} pitch={w.rig.pitch:F4}");
                    if(verify)
                    {
                        Near(w.rig.yaw,360,"normalized rotation",.003f);
                        Near(w.rig.pitch,30,"normalized elevation",.003f);
                    }
                    var fire=new TouchButton();
                    fire.BindLook(new LookGesture(),w.rig.AddLook,1.2f);
                    fire.OnPointerDown(Point(6,.4f*width,.5f*height));
                    for(int j=1;j<=samples;j++) fire.OnDrag(Point(6,.4f*width,height*(.5f+.05f*j/samples)));
                    w.Step();
                    if(verify) Near(w.rig.pitch,20.24f,"normalized fire slop",.002f);
                }
            }
            Screen.width=2200; Screen.height=1000;
            var walk=new World(hz);
            float rest=walk.Distance;
            walk.Forward();
            walk.stick.OnDrag(Point(1,150,650));
            for(int i=0;i<hz*2;i++) walk.Step();
            Console.WriteLine($"sprint {hz} distance_delta={walk.Distance-rest:F5} fov={walk.rig.cam.fieldOfView:F4}");
            if(verify) { Near(walk.Distance,rest,"no pace pumping"); Near(walk.rig.cam.fieldOfView,70,"stable lens"); }
            walk.rig.ToggleView();
            float peak=0;
            for(int i=0;i<2*hz;i++){walk.Step();if(i>=hz)peak=Math.Max(peak,walk.Distance);}
            Console.WriteLine($"first_person {hz} max_eye_offset_m={peak:F6}");
            if(verify) Near(peak,0,"no locomotion camera bob");
            foreach(Optic optic in Enum.GetValues(typeof(Optic)))
            {
                var w=new World(hz);
                w.rig.ironSensitivity=.6f; w.rig.holoSensitivity=.75f; w.rig.reflexSensitivity=1.3f;
                w.rig.mediumSensitivity=1.5f; w.rig.sniperSensitivity=1.8f;
                w.weapon.HasMountedHolo=optic==Optic.Holo;
                w.rig.SetAim(true,45,optic);
                w.Forward();
                for(int i=0;i<hz*2;i++) w.Step();
                float angle=w.rig.yaw;
                for(int i=0;i<hz;i++){w.rig.AddLook(new Vector2(100f/hz,-50f/hz));w.Step();}
                float gain=optic switch{Optic.Scope8=>1.8f,Optic.Acog=>1.5f,Optic.Holo=>.75f,Optic.RedDot=>1.3f,_=>.6f};
                float scale=optic==Optic.Scope8?.125f:optic==Optic.Acog?.25f:Mathf.Tan(22.5f*Mathf.Deg2Rad)/Mathf.Tan(35*Mathf.Deg2Rad);
                Near(w.rig.yaw-angle,20*scale*gain,"scope horizontal "+optic,.003f);
                Near(w.rig.pitch,10*scale*gain,"scope vertical "+optic,.003f);
                float yaw=w.rig.yaw;
                w.rig.SetAim(false,45,optic);
                for(int i=0;i<hz;i++) w.Step();
                Near(w.rig.yaw,yaw,"release no drift");
            }
#if !BASELINE
            if(verify)
            {
                foreach(Optic lens in Enum.GetValues(typeof(Optic)))
                {
                    var actor=new World(hz);
                    actor.rig.ToggleView();
                    actor.weapon.HasMountedHolo=lens==Optic.Holo;
                    var hip=new Vector3(.175f,-.162f,.35f);
                    actor.Forward();
                    for(int i=0;i<hz*3;i++)
                    {
                        bool ads=i>=hz/2 && i<2*hz;
                        if(i==hz/2 || i==2*hz) actor.rig.SetAim(ads,45,lens);
                        if(i==hz/3) actor.stick.OnDrag(Point(1,150,650));
                        if(i==hz) actor.stick.OnDrag(Point(1,260));
                        if(i==hz+hz/3) actor.stick.OnDrag(Point(1,40));
                        float before=actor.rig.yaw;
                        float sign=i%2==0?1:-1;
                        actor.rig.AddLook(new Vector2(sign*10,0));
                        actor.Step();
                        Check((actor.rig.yaw-before)*sign>0,"same frame turn "+lens);
                        var sight=new Vector3(.002f,-.07f,18f/actor.rig.cam.fieldOfView);
                        var position=actor.rig.WeaponOffset(hip,sight);
                        if(i>=hz && ads)
                        {
                            Near((position-sight).magnitude,0,"current lens depth "+lens,.000001f);
                            Near(actor.rig.CarryWeight(1),0,"no residual sprint tilt");
                        }
                        if(i<hz/2 || i>hz*2.5f)
                            Near((position-hip).magnitude,0,"hip at rest "+lens);
                    }
                }
                var lateral=new World(hz);
                float arm=lateral.Distance;
                lateral.stick.OnPointerDown(Point(1,250));
                foreach(int side in new[]{1,-1})
                {
                    float x=lateral.player.transform.position.x;
                    lateral.stick.OnDrag(Point(1,250+side*110));
                    for(int i=0;i<hz;i++)
                    {
                        lateral.Step();
                        Near(lateral.Distance,arm,"lateral framing");
                        Near(lateral.rig.yaw,0,"strafe without camera rotation");
                    }
                    Check((lateral.player.transform.position.x-x)*side>1,"strafe reversal");
                }
                lateral.stick.OnPointerUp(Point(1,140));
                for(int i=0;i<hz;i++) lateral.Step();
                var still=lateral.rig.cam.transform.position;
                for(int i=0;i<hz;i++) lateral.Step();
                Near((lateral.rig.cam.transform.position-still).magnitude,0,"idle camera after reversal");
                var limits=new World(hz);
                limits.rig.pitch=79;
                limits.rig.AddLook(new Vector2(0,-20));
                limits.rig.AddLook(new Vector2(0,10));
                limits.Step();
                Near(limits.rig.pitch,78,"pitch reversal in one frame");
                limits.Forward();
                Screen.width=1900;
                limits.Step();
                Near(limits.stick.Value.magnitude,0,"resize cancels stick");
                Screen.width=2200;
                float gait=1;
                for(int i=0;i<hz/10;i++) gait=GaitBlend.Release(gait,0,1f/hz);
                Near(gait,(float)Math.Exp(-3.8),"stop blend");
                foreach(float sens in new[]{.3f,2.5f})
                {
                    var g=new World(hz);
                    CameraRig.Sens=sens;
                    g.rig.SetAim(true,45,Optic.Acog);
                    float opacity=0;
                    for(int i=0;i<hz;i++)
                    {
                        g.Step();
                        float next=g.rig.ReticleOpacity(true);
                        Check(next>=opacity && next<=1,"reticle entry");
                        opacity=next;
                    }
                    Near(opacity,1,"reticle ready");
                    for(int i=0;i<hz;i++){g.rig.AddGyro(new Vector2(1,0),1,1f/hz);g.Step();}
                    Near(g.rig.yaw,Mathf.Rad2Deg*.25f,"independent gyro",.003f);
                    CameraRig.Sens=1;
                }
                var gesture=new LookGesture();
                gesture.Begin(1,0,0,0,2200,1000);
                gesture.Move(1,1,0,2200,1000,out _,out _);
                long initial=GC.GetAllocatedBytesForCurrentThread();
                float total=0;
                for(int i=2;i<=100001;i++)
                {
                    gesture.Move(1,i%2000,0,2200,1000,out float x,out _);
                    total+=x;
                }
                long bytes=GC.GetAllocatedBytesForCurrentThread()-initial;
                Console.WriteLine($"gesture 100000 calls delta={total} allocated_bytes={bytes}");
                Check(bytes==0 && total==0,"gesture allocation and drift");
            }
#endif
            var swap=new World(hz);
            swap.rig.SetAim(true,45,Optic.RedDot);
            for(int i=0;i<hz;i++) swap.Step();
            swap.rig.SetAim(true,45,Optic.Scope8);
            Console.WriteLine($"scope_swap {hz} progress={swap.rig.AdsProgress:F5}");
            if(verify)Near(swap.rig.AdsProgress,1,"no false ADS release on scope swap");
        }
    }
}
