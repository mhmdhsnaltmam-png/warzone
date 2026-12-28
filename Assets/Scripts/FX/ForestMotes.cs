using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // One persistent world-space emitter. No particles follow the camera into a building.
    internal sealed class ForestMotes
    {
        readonly ParticleSystem dust;
        readonly Transform source;
        bool active;

        internal ForestMotes(Transform owner)
        {
            var go = new GameObject("Woodland pollen");
            source = go.transform;
            source.SetParent(owner,false);
            source.rotation = Quaternion.LookRotation(new Vector3(.78f,.26f,.45f));
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = new ParticleSystem.MinMaxCurve(.18f,.64f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f,3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.016f,.037f);
            main.startColor = new Color(1f,.88f,.58f,.44f);
            var shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 4f;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0),new GradientAlphaKey(.85f,.35f),new GradientAlphaKey(0,1) });
            var color = dust.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Fx.Mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Plan(Vector3 p,int quality,bool onFoot)
        {
            if (!dust) return;
            bool emit = quality >= 2 && onFoot && p.y < 92 && p.y > -.3f && !Net.NetLobby.StormActive &&
                !ForestField.Blocked(p.x,p.z) && !Physics.Raycast(p+Vector3.up,Vector3.up,6f,~(1<<2),QueryTriggerInteraction.Ignore);
            if (!emit)
            {
                if (active) dust.Stop(true,ParticleSystemStopBehavior.StopEmitting);
                active = false;
                return;
            }
            source.position = p+Vector3.up*1.6f;
            var emission = dust.emission;
            emission.rateOverTime = quality >= 3 ? 7f : 4f;
            if (!active) dust.Play();
            active = true;
        }
    }
}
