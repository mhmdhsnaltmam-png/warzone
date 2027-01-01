// Test doubles for isolated input and motion replay ONLY. These are never imported
// into Assets. The floor and supplied cast distances are not a PhysX simulation.
using System;
using UnityEngine;

namespace UnityEngine
{
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int n) {} }
    public class RequireComponent : Attribute { public RequireComponent(Type t) {} }
    public class Header : Attribute { public Header(string s) {} }
    public class Object { public static implicit operator bool(Object o) => o != null; }
    public class MonoBehaviour : Object
    {
        public bool isActiveAndEnabled = true;
        public bool enabled = true;
        public Transform transform = new Transform();
        public MonoBehaviour gameObject => this;
        public T AddComponent<T>() where T:new() => new T();
        public CharacterController controller;
        public T GetComponent<T>() where T:class => controller as T;
    }

    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero => default;
        public float sqrMagnitude => x*x+y*y;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float k)=>new(a.x*k,a.y*k);
        public static Vector2 operator /(Vector2 a,float k)=>a*(1f/k);
        public static Vector2 ClampMagnitude(Vector2 v,float k)=>v.magnitude>k?v*(k/v.magnitude):v;
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero=>default;
        public static Vector3 one=>new(1,1,1);
        public static Vector3 forward=>new(0,0,1);
        public static Vector3 back=>new(0,0,-1);
        public static Vector3 down=>new(0,-1,0);
        public static Vector3 up=>new(0,1,0);
        public float sqrMagnitude=>Dot(this,this);
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude<1e-6f?zero:this/magnitude;
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
        public static Vector3 operator /(Vector3 a,float k)=>a*(1f/k);
        public static Vector3 ClampMagnitude(Vector3 v,float k)=>v.magnitude>k?v*(k/v.magnitude):v;
        public static Vector3 MoveTowards(Vector3 a,Vector3 b,float k)=>a+ClampMagnitude(b-a,k);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float k)=>a+(b-a)*Mathf.Clamp01(k);
    }
    public struct Quaternion
    {
        internal System.Numerics.Quaternion q;
        public static Quaternion Euler(float x,float y,float z)=>new Quaternion {
            q=System.Numerics.Quaternion.CreateFromYawPitchRoll(y*Mathf.Deg2Rad,x*Mathf.Deg2Rad,z*Mathf.Deg2Rad) };
        public static Vector3 operator *(Quaternion r,Vector3 v) {
            var p=System.Numerics.Vector3.Transform(new System.Numerics.Vector3(v.x,v.y,v.z),r.q);
            return new Vector3(p.X,p.Y,p.Z);
        }
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new Quaternion {q=a.q*b.q};
    }
    public static class Mathf
    {
        public const float PI=MathF.PI, Deg2Rad=PI/180, Rad2Deg=180/PI;
        public static float Abs(float v)=>MathF.Abs(v);
        public static float Tan(float v)=>MathF.Tan(v);
        public static float Sin(float v)=>MathF.Sin(v);
        public static float Cos(float v)=>MathF.Cos(v);
        public static float Atan(float v)=>MathF.Atan(v);
        public static float Exp(float v)=>MathF.Exp(v);
        public static float Sqrt(float v)=>MathF.Sqrt(v);
        public static float Pow(float a,float b)=>MathF.Pow(a,b);
        public static int CeilToInt(float v)=> (int)MathF.Ceiling(v);
        public static int Clamp(int v,int a,int b)=>Math.Clamp(v,a,b);
        public static float Clamp(float v,float a,float b)=>Math.Clamp(v,a,b);
        public static float Clamp01(float v)=>Clamp(v,0,1);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        public static float InverseLerp(float a,float b,float v)=>a==b?0:Clamp01((v-a)/(b-a));
        public static float SmoothStep(float a,float b,float t) { t=Clamp01(t);return Lerp(a,b,t*t*(3-2*t)); }
        public static float MoveTowards(float a,float b,float t)=>a+Clamp(b-a,-t,t);
        public static float Repeat(float v,float t)=>v-MathF.Floor(v/t)*t;
        public static float DeltaAngle(float a,float b)=>Repeat(b-a+180,360)-180;
    }
    public class Transform : Object
    {
        public Transform parent;
        public Vector3 position,localScale;
        public Quaternion rotation=Quaternion.Euler(0,0,0);
        public Vector3 right=>rotation*new Vector3(1,0,0);
        public Vector3 forward=>rotation*Vector3.forward;
        public bool IsChildOf(Transform t)=>false;
        public Vector3 InverseTransformDirection(Vector3 v)=>new Quaternion{q=System.Numerics.Quaternion.Inverse(rotation.q)}*v;
        public void SetPositionAndRotation(Vector3 p,Quaternion r) {position=p;rotation=r;}
    }
    public class RectTransform : Transform { public Vector2 anchoredPosition; }
    public static class RectTransformUtility
    {
        public static bool ScreenPointToLocalPointInRectangle(RectTransform r,Vector2 p,Camera c,out Vector2 v) { v=p; return true; }
    }
    public enum TouchPhase { Ended, Canceled }
    public struct Touch { public int fingerId; public TouchPhase phase; }
    public static class Input
    {
        public static Touch[] samples=Array.Empty<Touch>();
        public static int touchCount=>samples.Length;
        public static Touch GetTouch(int i)=>samples[i];
    }
    public static class Time { public static float deltaTime=1/60f, timeScale=1, time; }
    public static class Screen { public static int height=1000,width=2200; }
    public static class PlayerPrefs
    {
        public static float GetFloat(string s,float v)=>v;
        public static void SetFloat(string s,float v) {}
    }
    public class Camera : MonoBehaviour
    {
        public float fieldOfView,nearClipPlane,farClipPlane,aspect=2.2f;
        public bool useOcclusionCulling;
    }
    public class Collider : MonoBehaviour {}
    public enum CollisionFlags { None=0,Sides=1,Above=2,Below=4 }
    public class CharacterController : Collider
    {
        public bool enabled=true,isGrounded=true;
        public Vector3 velocity,center;
        public float radius,height,stepOffset,slopeLimit;
        public float stopZ=float.PositiveInfinity;
        public CollisionFlags Move(Vector3 v) {
            Vector3 next=transform.position+v;
            isGrounded=next.y<=Physics.floor;
            if (isGrounded) next.y=Physics.floor;
            bool side=next.z>stopZ;
            if (side) next.z=stopZ;
            velocity=(next-transform.position)/Time.deltaTime;
            transform.position=next;
            return (isGrounded?CollisionFlags.Below:CollisionFlags.None) | (side?CollisionFlags.Sides:CollisionFlags.None);
        }
    }
    public struct Ray { public Ray(Vector3 o,Vector3 d) {} }
    public enum QueryTriggerInteraction { Ignore }
    public struct RaycastHit
    {
        public float distance;
        public Vector3 normal,point;
        public Transform transform;
        public Collider collider;
        public Object rigidbody;
    }
    public static class Physics
    {
        public static float floor,wall=float.PositiveInfinity;
        public static bool ceiling,inside,queriesHitBackfaces;
        public static float pane=float.PositiveInfinity, lintel=float.PositiveInfinity, jamb=float.PositiveInfinity;
        public static bool CheckSphere(Vector3 o,float r,int m,QueryTriggerInteraction q)=>inside || o.y+r>=lintel;
        public static bool CheckCapsule(Vector3 a,Vector3 b,float r,int m,QueryTriggerInteraction q)=>ceiling;
        public static int OverlapCapsuleNonAlloc(Vector3 a,Vector3 b,float r,Collider[] hits,int m,QueryTriggerInteraction q)
        {
            if (!ceiling) return 0;
            hits[0]=new Collider();
            return 1;
        }
        public static bool Raycast(Vector3 o,Vector3 d,float l,int m,QueryTriggerInteraction q)=>Raycast(o,d,out _,l,m,q);
        public static bool Raycast(Vector3 o,Vector3 d,out RaycastHit h,float l,int m,QueryTriggerInteraction q)
        {
            h=new RaycastHit {distance=o.y-floor,normal=Vector3.up,point=new Vector3(o.x,floor,o.z)};
            if (queriesHitBackfaces && d.z<-.5f && pane<=l) { h.distance=pane; return true; }
            return d.y<-.99f && h.distance>=0 && h.distance<=l;
        }
        public static bool SphereCast(Vector3 o,float r,Vector3 d,out RaycastHit h,float l,int m,QueryTriggerInteraction q)
        {
            float stop=wall;
            if (d.x>.1f) stop=MathF.Min(stop,jamb);
            if (d.y>0f) stop=MathF.Min(stop,(lintel-o.y-r)/d.y);
            h=new RaycastHit { distance=stop };
            return stop<l;
        }
    }
}
namespace UnityEngine.EventSystems
{
    public class BaseEventData {}
    public class PointerEventData : BaseEventData
    {
        public Vector2 position,delta;
        public Camera pressEventCamera;
        public bool useDragThreshold=true;
        public int pointerId;
    }
    public interface IPointerDownHandler { void OnPointerDown(PointerEventData e); }
    public interface IPointerUpHandler { void OnPointerUp(PointerEventData e); }
    public interface IDragHandler { void OnDrag(PointerEventData e); }
    public interface IInitializePotentialDragHandler { void OnInitializePotentialDrag(PointerEventData e); }
    public interface ICancelHandler { void OnCancel(BaseEventData e); }
}
namespace WarZone
{
    public enum Optic { Iron,Scope8,Acog,Holo,RedDot }
    public class WeaponSystem : MonoBehaviour {
        public bool TriggerActive,HasMountedHolo,ScopeHidden;
        public void SetAim(bool b) {}
        public void PressFire(bool b) {}
    }
    public class SoldierModel : MonoBehaviour { public bool BodyVisible; public void SetVisible(bool v)=>BodyVisible=v; }
    public class TrainingCar : MonoBehaviour { public static TrainingCar Instance; }
    public class JetFlight : MonoBehaviour { public static JetFlight Instance; public bool Piloted; }
    public class DropAircraft
    {
        public byte Index;
        public bool Visible;
        public DropAircraft(bool b) {}
        public void Clear() {}
        public void Hide()=>Visible=false;
        public void SetInterior(bool inside) {}
        public void Place(Vector3 v)=>Visible=true;
        public bool Select(byte i,Transform t) {Index=i;return true;}
    }
    public class CabinPresentation {
        public static Vector3 Seat(int i)=>CabinLayout.Seat(i);
        public static float SeatYaw(int i)=>CabinLayout.Yaw(i);
        public void Show(Transform parent,Vector3 p) {}
        public void Hide() {}
        public void Clear() {}
    }
    public class ParachuteView : MonoBehaviour {public void Show(bool b){}}
    public struct GroundContactFx { public void Sample(Vector3 a,Vector3 b,bool c,bool d,bool e) {} }
    public static class Sfx { public static void Play(string s,Vector3 p,float a,float b,float c) {} }
    public static class Phase1CharacterFactory {public const float StandingHeight=1.8f;}
    public static class EnemyAI {public const int EnemyLayer=8;}
    public static class IslandTerrainStreamer {public static float SampleHeight(float x,float z)=>Physics.floor;}
}
namespace WarZone.Net
{
    public static class NetLobby {
        public static bool RouteHost;
        public static float RouteElapsed;
        public static int LocalCabinSlot;
        public static bool CabinWaitingForPeers;
        public static void PublishAircraft() {}
        public static void Toast(string s) {}
    }
}
