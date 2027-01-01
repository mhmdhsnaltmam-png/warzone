// Local deterministic regression replay. No dependency on a CI runner or Unity project import.
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using WarZone;

partial class Replay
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
        pad.OnPointerDown(Point(99,-20));
        pad.OnDrag(Point(99,800));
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
        var last=Point(8,230);
        last.delta=new Vector2(10,0);
        Input.samples=new[]{new Touch {fingerId=8,phase=TouchPhase.Ended}};
        fire.OnPointerUp(last);
        w.Step();
        Near(w.rig.yaw,115.76f,"release displacement once");
        fire.OnPointerDown(Point(8,180));
        Input.samples[0].phase=TouchPhase.Canceled;
        fire.OnPointerUp(last);
        w.Step();
        Near(w.rig.yaw,115.76f,"canceled position ignored");
        Input.samples=Array.Empty<Touch>();
        pad.OnPointerDown(Point(91,150));
        pad.CancelForMenu();
        pad.OnDrag(Point(91,600));
        pad.OnPointerUp(Point(91,600));
        w.Step();
        Near(w.rig.yaw,115.76f,"menu cancels held pointer");
        fire.OnPointerDown(Point(27,150));
        int released=release;
        fire.CancelForMenu();
        fire.OnPointerUp(Point(27,150));
        Check(released==release,"menu cancellation is not a map click");
        pad.OnPointerDown(Point(91,150));
        pad.OnDrag(Point(91,160));
        w.Step();
        Near(w.rig.yaw,117.76f,"new press after resume");
    }

    static void Camera(int hz)
    {
        var w=new World(hz);
        float rest=w.Distance;
        for(int i=0;i<hz;i++) w.Step();
        Near(w.Distance,rest,"stationary");
        Physics.jamb=.28f;
        w.Step();
        Check(w.Distance>2.7f && w.rig.body.BodyVisible,"free centre path beside jamb");
        for(int i=0;i<hz;i++)
        {
            Physics.jamb=i%2==0 ? float.PositiveInfinity : .28f;
            w.Step();
            Near(w.rig.cam.transform.position.x,0,"no alternating shoulder snaps");
        }
        Physics.jamb=float.PositiveInfinity;
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.Distance,rest,"shoulder returns");
        Physics.lintel=1.69f;
        w.Step();
        Check(w.rig.cam.transform.position.y<1.69f && w.Distance>1f,"low lintel recovery");
        Physics.lintel=float.PositiveInfinity;
        for(int i=0;i<hz;i++) w.Step();
        Physics.pane=.93f;
        w.Step();
        Check(w.Distance<.93f && w.rig.body.BodyVisible,"reverse pane without false first person");
        Check(!Physics.queriesHitBackfaces,"restore global backface flag");
        Physics.queriesHitBackfaces=true;
        w.Step();
        Check(Physics.queriesHitBackfaces,"respect existing backface setting");
        Physics.queriesHitBackfaces=false;
        Physics.pane=float.PositiveInfinity;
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
            Check(w.Distance-old<=6f/hz+.001f,"release speed bounded");
            Check(w.Distance>=old-.0001f && w.Distance<=rest+.0001f,"recovery bounded");
        }
        Near(w.Distance,rest,"recovered");
        w.weapon.HasMountedHolo=true;
        for(int i=0;i<4;i++)
        {
            w.rig.SetAim(true,45,Optic.Holo);
            float lastAlpha=0;
            bool faded=false;
            for(int n=0;n<hz/3;n++)
            {
                float old=w.Distance;
                w.Step();
                Check(w.Distance<=old+.0001f,"ADS approach");
                float alpha=w.rig.BezelOpacity;
                Check(alpha>=lastAlpha && alpha<=1,"bezel monotone");
                faded |= alpha>0 && alpha<1;
                lastAlpha=alpha;
                if (w.Distance<.96f) Check(!w.rig.body.BodyVisible,"hair on entry");
            }
            Near(w.Distance,0,"eye locked");
            Check(faded && lastAlpha==1,"continuous sight entry");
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
        for(int i=0;i<hz*4;i++) frame.Tick(1f/hz,false,true,22-5.5f*i/hz);
        Check(frame.Flight<.06f,"anticipatory landing");
        Console.WriteLine($"camera {hz} Hz, flight weight at touchdown {frame.Flight:F5}, rest {rest:F4} m");
    }

    static void Doorway(int hz)
    {
        var w = new World(hz);
        w.player.controller.stopZ = 1f;
        w.Forward();
        for(int i=0;i<hz;i++) w.Step();
        Near(w.player.transform.position.z,1,"wall stays solid");
        Near(w.player.HorizontalSpeed,0,"no simulated walk through obstacle");
        w.stick.OnDrag(Point(1,150,390));
        w.Step();
        Check(w.player.transform.position.z<1f,"first reverse frame clears jamb");
        w.player.controller.stopZ=float.PositiveInfinity;
        for(int i=0;i<6;i++)
        {
            Physics.floor=-.148f;
            w.Step();
            Check(w.player.GroundedNow,"inner descending step");
            Physics.floor=-.445f;
            w.Step();
            Check(w.player.GroundedNow,"outer descending step");
            Physics.floor=0;
            w.Step();
        }
    }

    static void MovingAim(int hz,bool sprint,bool scoped)
    {
        var w=new World(hz);
        w.Forward();
        w.player.sprinting=sprint;
        if(scoped) w.rig.SetAim(true,10,Optic.Scope8);
        w.weapon.TriggerActive=true;
        for(int i=0;i<hz;i++) w.Step();
        Vector3 start=w.player.transform.position;
        float drift=0;
        for(int i=1;i<=hz;i++)
        {
            Time.time=(float)i/hz;
            w.rig.yaw=i*180f/hz;
            w.Step();
            var expected=Quaternion.Euler(w.rig.pitch,w.rig.yaw,0)*Vector3.forward;
            drift=Math.Max(drift,(expected-w.rig.cam.transform.forward).magnitude);
        }
        var travel=w.player.transform.position-start;
        Console.WriteLine($"curve {hz} sprint={sprint} scoped={scoped} x={travel.x:F6} z={travel.z:F6} drift={drift:F7}");
        Near(travel.z,0,"half-circle endpoint",.001f);
        Near(travel.x,2f*(sprint ? w.player.sprintSpeed : w.player.walkSpeed)/Mathf.PI,"arc radius",.001f);
        Near(drift,0,"moving centerline",.00001f);
        Time.time=0;
    }

    static void FiringView(int hz)
    {
        foreach(Optic optic in Enum.GetValues(typeof(Optic)))
        foreach(bool first in new[]{false,true})
        {
            var w=new World(hz);
            w.rig.firstPerson=first;
            w.weapon.HasMountedHolo=optic==Optic.Holo;
            Check(!w.rig.ClearSight,"ordinary shot effects available");
            w.rig.SetAim(true,45,optic);
            Check(w.rig.ClearSight,"suppress flash immediately on ADS");
            w.Forward();
            w.weapon.TriggerActive=true;
            for(int i=0;i<hz;i++) w.Step();
            float pitch=w.rig.pitch, yaw=w.rig.yaw;
            w.rig.RecordShot();
            Check(w.rig.ShotRecovery,"brief firing pose");
            for(int i=0;i<hz;i++)
            {
                Time.time=(i+1f)/hz;
                if(i<hz/2) w.rig.RecordShot();
                w.Step();
                Near(w.rig.pitch,pitch,"ADS burst pitch stable");
                Near(w.rig.yaw,yaw,"ADS burst yaw stable");
                var forward=Quaternion.Euler(w.rig.pitch,w.rig.yaw,0)*Vector3.forward;
                Check(w.rig.ClearSight,"suppress local effects through burst");
                Near((forward-w.rig.cam.transform.forward).magnitude,0,"moving firing centerline",.00001f);
            }
            Near(w.rig.pitch,pitch,"ADS pitch stable");
            Near(w.rig.yaw,yaw,"ADS yaw stable");
            Check(!w.rig.ShotRecovery,"pose recovers");
            w.rig.SetAim(false,45,optic);
            Check(w.rig.ClearSight,"no flash during exit");
            w.weapon.TriggerActive=false;
            for(int i=0;i<hz;i++) w.Step();
            Check(!w.rig.ClearSight,"restore ordinary effects");
            w.weapon.TriggerActive=true;
            for(int i=0;i<hz;i++)
            {
                w.rig.RecordShot();
                w.Step();
                Near(w.rig.pitch,pitch,"hip burst pitch stable");
                Near(w.rig.yaw,yaw,"hip burst yaw stable");
            }
            Time.time=0;
        }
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
        Near(w.player.HorizontalSpeed,0,"deceleration");
        Near(stop-walk,.5f*4.5f*4.5f/(45f*1.18f),"stopping distance");
        Near(walk,WalkIrregular(),"walk distance vs irregular frames",.002f);
        Time.deltaTime=1f/hz;
        float peak=0;
        w.player.Jump();
        for(int i=0;i<hz;i++)
        {
            w.Step();
            peak=Math.Max(peak,w.player.transform.position.y);
        }
        Near(peak,1.1f,"unchanged jump height",.004f);
        Check(w.player.GroundedNow && w.player.Grounded,"land after jump");
        Console.WriteLine($"motion {hz} Hz, walk 1s {walk:F6}, stop {stop:F6}, jump peak {peak:F5} m");
    }

    static float WalkIrregular()
    {
        var w=new World(60);
        w.Forward();
        int[] ms={7,39,12,83,4,15,11,31,8,19,17,30,382,12,6,20,64,37,90,113};
        int total=0;
        foreach(int n in ms)
        {
            Time.deltaTime=n*.001f;
            w.Step();
            total+=n;
        }
        Check(total==1000,"replay duration");
        return w.player.transform.position.z;
    }

    static void Contacts(int hz)
    {
        var w=new World(hz);
        w.Forward();
        w.stick.OnDrag(Point(1,380,650));
        w.Step();
        Check(!w.player.sprinting,"diagonal below forward threshold");
        w.stick.OnDrag(Point(1,150,650));
        for(int n=0;n<hz;n++) w.Step();
        Check(w.player.sprinting,"sprint gesture");
        Near(w.player.HorizontalSpeed,7.8f,"sprint cap",.002f);
        w.stick.OnDrag(Point(1,150,390));
        for(int n=0;n<hz;n++) w.Step();
        Near(w.player.TravelDirection.y,-4.5f,"reverse",.002f);
        w.stick.OnDrag(Point(1,260,500));
        for(int n=0;n<hz;n++) w.Step();
        Near(w.player.TravelDirection.x,4.5f,"strafe",.002f);

        Physics.floor=-.24f;
        w.Step();
        Check(w.player.GroundedNow,"walk down one step");
        Near(w.player.transform.position.y,Physics.floor,"step support");
        Physics.floor=-2;
        w.Step();
        Check(!w.player.GroundedNow,"no snap off ledge");
        w.player.Jump();
        w.Step();
        Check(!w.player.GroundedNow && w.player.controller.velocity.y>0,"coyote time");
        for(int i=0;i<hz*2;i++) w.Step();
        Check(w.player.GroundedNow,"landing");
        w.stick.OnPointerUp(Point(1,260,500));
        w.player.ToggleProne();
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.player.EyeHeight,.55f,"prone");
        Physics.ceiling=true;
        w.player.ToggleCrouch();
        w.player.Jump();
        w.Step();
        Check(w.player.stance==Stance.Prone,"blocked crouch and rise");
        Physics.ceiling=false;
        w.player.ToggleCrouch();
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.player.EyeHeight,1.05f,"crouch");
        w.player.ToggleCrouch();
        for(int i=0;i<hz/2;i++) w.Step();
        Near(w.player.EyeHeight,1.65f,"stand");
        w.player.Teleport(new Vector3(25,1,20));
        Check(!w.player.GroundedNow && w.player.MoveInput.magnitude==0,"teleport reset");
        w.player.RespawnReady = _ => false;
        for(int i=0;i<3;i++) w.Step();
        Near(w.player.transform.position.y,1f,"no movement over missing seam");
        w.player.RespawnReady = _ => true;
        w.Step();
        Check(w.player.RespawnReady==null && w.player.transform.position.y<1,"resume on readiness");
        w.player.RespawnReady = _ => false;
        w.player.Teleport(new Vector3(25,1,20));
        Check(w.player.RespawnReady==null,"superseding teleport clears wait");
        int jumps=0;
        w.player.Jumped+=()=>jumps++;
        for(int i=0;i<hz && w.player.transform.position.y>Physics.floor+.38f;i++) w.Step();
        Check(w.player.transform.position.y<=Physics.floor+.38f,"fall reaches buffer window");
        w.player.Jump();
        for(int i=0;i<hz;i++) w.Step();
        Check(jumps==1,"buffered jump exactly once");
    }

    static void Drop(int hz)
    {
        var w=new World(hz);
        w.player.StartDrop(Vector3.zero);
        w.player.OpenChute();
        Check(w.player.ChuteOpen,"canopy");
        float last=100;
        for(int i=0;i<hz*32 && w.player.Dropping;i++)
        {
            w.Step();
            if(w.player.transform.position.y<12)
            {
                Check(w.Distance<=last+.005f,"smooth final approach over plane");
                last=w.Distance;
            }
        }
        Check(w.player.GroundedNow && !w.player.Dropping && !w.player.ChuteOpen,"touchdown");
        Check(w.Distance < 3.3f,"short arm by landing");
    }

    static void SharedCabinAndDescent()
    {
        var seats=new System.Collections.Generic.Dictionary<ulong,byte>();
        var departed=new System.Collections.Generic.List<ulong>();
        CabinLayout.Assign(seats,new ulong[]{0,11,42,93},departed);
        Check(seats.Count==4,"four slots");
        for(int i=0;i<4;i++) for(int j=i+1;j<4;j++)
            Check((CabinLayout.Seat(i)-CabinLayout.Seat(j)).magnitude>2f,"seat separation");
        byte host=seats[0],existing=seats[42],vacant=seats[11];
        CabinLayout.Assign(seats,new ulong[]{93,42,0,1001},departed);
        Check(seats[0]==host && seats[42]==existing && seats[1001]==vacant && !seats.ContainsKey(11),"stable roster and seat reuse");
        float first=0;
        foreach(int hz in new[]{30,60,90,120})
        {
            // Constant cap is integrated exactly for every event rate.
            float v=-6f, pos=0f;
            for(int i=0;i<hz*3;i++) pos+=DropDescent.Step(ref v,-22f,-11f,1f/hz);
            Near(pos,-33f+25f/44f,"terminal velocity integrated",.0015f);
            Near(v,-11f,"terminal cap");
            var w=new World(hz);
            WarZone.Net.NetLobby.RouteElapsed=2f;
            WarZone.Net.NetLobby.LocalCabinSlot=1;
            w.player.BoardTransport(true);
            Check(w.player.OnSharedFlight && w.player.TransportVisible,"shared aircraft visible");
            w.Step();
            Near((w.rig.cam.transform.position-w.player.CabinPosition).magnitude,69f,"exterior flight camera",.001f);
            WarZone.Net.NetLobby.RouteHost=true;
            w.player.SwitchAircraft();
            w.Step();
            Check(w.player.TransportVisible && w.player.AircraftIndex==1,"host changes visible aircraft");
            WarZone.Net.NetLobby.RouteHost=false;
            w.player.SwitchAircraft();
            Check(w.player.AircraftIndex==1,"passenger cannot switch aircraft");
            WarZone.Net.NetLobby.CabinWaitingForPeers=true;
            w.player.BailOut();
            Check(w.player.OnTransport,"wait for common route");
            WarZone.Net.NetLobby.CabinWaitingForPeers=false;
            w.player.BailOut();
            Check(!w.player.OnTransport && w.player.ChuteOpen,"jump exits cabin");
            // Start at 410 m to reproduce a full flight descent.
            w.player.Teleport(new Vector3(0,0,0)); w.player.BoardTransport(false); w.player.BailOut();
            int n=0;
            while(w.player.Dropping && n<hz*100) { w.Step(); n++; }
            float duration=(float)n/hz;
            Check(w.player.GroundedNow && !w.player.Dropping,"410m touchdown");
            Check(duration<50f && duration>30f,"fast but staged descent");
            if(first==0) first=duration; else Near(duration,first,"landing time across rates",.15f);
            Console.WriteLine($"410m drop {hz}Hz = {duration:F3}s");
        }
    }
    static void CenteredLayoutAndFlightView()
    {
        foreach (var size in new[]{(2200,1000),(2400,1080),(1920,1080),(1280,720),(1080,2400)})
        foreach(float aspect in new[]{16f/9f, 9f/16f, 1f})
        {
            CameraArtLayout.Size(size.Item1,size.Item2,aspect,out float w,out float h);
            Check(w<=size.Item1*.84f+.001f && h<=size.Item2*.84f+.001f,"camera art respects HUD margins");
            Near(w/h,aspect,"art aspect",.0001f);
            Check(w>0 && h>0,"art visible");
        }
        foreach(int hz in new[]{30,60,90,120})
        {
            float display=0,dt=1f/hz;
            Near(CabinViewClock.Advance(display,0,dt,true),0,"wait stationary");
            Near(CabinViewClock.Advance(display,5,dt,false),5,"resume after large route gap");
            for(int i=1;i<=hz*4;i++)
            {
                float clock=i*dt+((i%2==0) ? .035f : -.035f);
                float next=CabinViewClock.Advance(display,clock,dt,false);
                Check(next>=display && next-display<=dt*1.35f+.00001f,"monotonic bounded cabin view");
                display=next;
            }
            Near(display,4,"cab view tracks clock",.025f);
            var orbit=new VehicleOrbit();
            orbit.Drag(70,15);
            var forward=orbit.Step(dt,false)*Vector3.forward;
            for(int i=0;i<hz*3;i++)
                Near((orbit.Step(dt,false)*Vector3.forward-forward).magnitude,0,"no delayed flight camera return");
            var actor=new World(hz);
            actor.player.BoardTransport(false);
            actor.Step();
            actor.rig.AddLook(new Vector2(0,-10000));
            actor.Step();
            Near(actor.rig.pitch,47,"exterior pitch stops");
            actor.rig.AddLook(new Vector2(0,10));
            actor.Step();
            Check(actor.rig.pitch<47,"reverse immediately from transport limit");
            WarZone.Net.NetLobby.RouteElapsed=2f;
            actor=new World(hz);
            actor.player.BoardTransport(true);
            actor.Step();
            actor.rig.AddLook(new Vector2(0,-10000));
            actor.Step();
            Near(actor.rig.pitch,47,"shared exterior pitch stops");
            actor.rig.AddLook(new Vector2(0,10));
            actor.Step();
            Check(actor.rig.pitch<47,"cabin reverse immediately");
            actor.player.BailOut();
            actor.Step();
            Check(actor.Distance>55 && actor.Distance<73,"shared exterior jump continuity");
            for(int step=0;step<2*hz;step++) actor.Step();
            Check(actor.Distance<15,"shared jump settles at parachute distance");
        }
    }
    static void HudContact()
    {
        HudHoldContact control=default;
        control.BeginFrame(2200,1000);
        control.Sample(3,true,true,false); // movement contact began elsewhere
        Check(!control.EndFrame(),"outside press does not capture");
        control.BeginFrame(2200,1000);
        control.Sample(3,false,true,true); // pre-existing drag crossing control
        Check(!control.EndFrame(),"foreign drag does not capture");
        control.BeginFrame(2200,1000);
        control.Sample(3,false,true,false);
        control.Sample(8,true,true,true);
        Check(control.EndFrame(),"second contact captures while first is active");
        for(int i=0;i<120;i++)
        {
            control.BeginFrame(2200,1000);
            control.Sample(3,false,true,i%2==0);
            control.Sample(8,false,true,true);
            Check(control.EndFrame(),"independent held contact");
        }
        control.BeginFrame(2200,1000);
        control.Sample(3,false,true,true);
        control.Sample(8,false,false,true);
        Check(!control.EndFrame(),"owner release independent of other contact");
        control.BeginFrame(2200,1000);
        control.Sample(9,true,true,true);
        Check(control.EndFrame(),"fresh owner");
        control.BeginFrame(1920,1080);
        control.Sample(9,false,true,true);
        Check(!control.EndFrame(),"resize cancels contact");
        control.BeginFrame(1920,1080);
        control.Sample(10,true,true,true);
        Check(control.EndFrame(),"contact restart");
        control.BeginFrame(1920,1080);
        Check(!control.EndFrame(),"missing contact cancels");
        control.BeginFrame(1920,1080);
        control.Sample(11,true,true,true);
        Check(control.EndFrame(),"manual reset setup");
        control.Reset();
        Check(!control.Active,"manual reset");
    }
    static void Main(string[] args)
    {
        bool measure = args.Length>0 && args[0]=="--measure";
        var operatorTest = new PlayerController();
        var aircraftTest = new Transform();
        operatorTest.transform.position = new Vector3(5,2,9);
        operatorTest.BeginRemote(aircraftTest);
        aircraftTest.position = new Vector3(130,85,190);
        Check(!operatorTest.enabled && PlayerController.StreamAt(operatorTest.transform).x==130,"remote view streams aircraft");
        operatorTest.EndRemote(true);
        Check(operatorTest.enabled && PlayerController.StreamAt(operatorTest.transform).x==5 &&
              operatorTest.transform.position.y==2 && operatorTest.transform.position.z==9,"pilot stays at launch");
        operatorTest.BeginRemote(aircraftTest);
        operatorTest.EndRemote(false);
        Check(!operatorTest.enabled && PlayerController.RemoteView==null,"death releases drone without reviving player");
        Precision(!measure);
        if (measure) return;
        Touch();
        foreach(int hz in new[]{30,60,90,120})
        {
            TrainSpring spring = default;
            for(int j=0;j<4*hz;j++)
            {
                spring.Step(1f/hz,j<hz ? 8 : 0);
                Check(spring.angle>=0 && spring.angle<=12,"bounded train");
            }
            Near(spring.angle,0,"train rest");
            spring.Step(.25f,8);
            Near(spring.speed,0,"reset hitch");
        }
        Check(!FrameBudget.Pressure(-1,0) && !FrameBudget.Pressure(2,0),"unknown and moderate heat");
        Check(FrameBudget.Pressure(3,0) && FrameBudget.Pressure(-1,1),"severe heat or memory warning");
        Check(FrameBudget.Resolve(60,0,2)==30 && FrameBudget.Resolve(90,0,2)==45,"balanced display divisor");
        for(int state=0;state<4;state++)
        for(int mode=0;mode<=5;mode++)
        {
            bool visible=RemotePresentation.Body((state&1)!=0,mode,(state&2)!=0);
            Check(visible==(mode==0 && (state&1)!=0 && (state&2)==0),"shared cabin visibility matrix");
        }
        SharedCabinAndDescent();
        CenteredLayoutAndFlightView();
        HudContact();
        Check(RemotePresentation.HoldHeading(true,2,0,.14f) &&
            !RemotePresentation.HoldHeading(true,2,0,.21f) &&
            !RemotePresentation.HoldHeading(true,2,.01f,.14f),"packet gap heading");
        Check(FrameBudget.Resolve(120,0,3)==60 && FrameBudget.Resolve(60,0,1)==30,"auto rate");
        Check(FrameBudget.Resolve(120,30,3)==30 && FrameBudget.Resolve(90,60,3)==45,"manual rate");
        Check(FrameBudget.Slow(23,30,21,92) && !FrameBudget.Slow(59,60,40,236),"throughput vs jitter");
        float credit=0;
        for(int j=0;j<16;j++) credit=FrameBudget.Recovery(credit,4,59,60,j%4==3?15:0,236);
        Check(credit>=40,"intermittent jitter no longer locks low");
        Near(FrameBudget.Recovery(credit,4,40,60,40,160),0,"cancel recovery on overload");
        foreach(int hz in new[]{30,60,90,120})
        {
            foreach(int events in new[]{30,60,90,120,240})
            {
                Drag(events,hz,0);
                Drag(events,hz,1.2f);
            }
            Camera(hz);
            Motion(hz);
            MovingAim(hz,false,false);
            MovingAim(hz,true,true);
            FiringView(hz);
            Doorway(hz);
            Contacts(hz);
            Drop(hz);
        }
        Console.WriteLine($"PASS {assertions} assertions. Synthetic replay only.");
    }
}
