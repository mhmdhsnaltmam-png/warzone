using System;
using UnityEngine;

namespace WarZone
{
    /// صحة + درع. الدرع يمتص 60% من الضرر حتى ينفد.
    public class Health : MonoBehaviour
    {
        public float maxHealth = 100f, maxArmor = 0f;
        public float health, armor;
        public event Action<Health> Changed;
        public event Action<Health, GameObject> Died;
        public bool IsDead => health <= 0f;
        public bool invulnerable;
        public bool IsDowned { get; private set; }
        internal Func<Health, GameObject, bool> BeforeLethal;
        internal void ReviveDowned(float amount)
        {
            if (!IsDowned) return;
            IsDowned=false; health=Mathf.Clamp(amount,1f,maxHealth); armor=0f;
            Changed?.Invoke(this);
        }
        internal void FinishDowned()
        {
            if (!IsDowned) return;
            IsDowned=false;health=0f;Changed?.Invoke(this);Died?.Invoke(this,null);
        }
        // Online bot replicas forward game damage to the host instead of changing local state.
        internal Func<float, GameObject, bool> ForwardReplicaDamage;

        void Awake() { health = maxHealth; armor = maxArmor; }

        public void Init(float maxHp, float maxAr)
        {
            maxHealth = maxHp; maxArmor = maxAr; health = maxHp; armor = maxAr; IsDowned=false;
            Changed?.Invoke(this);
        }

        public void Damage(float amount, GameObject source = null)
        {
            if (IsDead || IsDowned || invulnerable || amount <= 0f) return;
            if (ForwardReplicaDamage != null && ForwardReplicaDamage(amount, source)) return;
            float absorbed = Mathf.Min(armor, amount * .6f);
            armor -= absorbed;
            float next = Mathf.Max(0f, health - (amount - absorbed));
            if(next<=0f && BeforeLethal!=null && BeforeLethal(this,source))
            {
                health=1f;armor=0f;IsDowned=true;Changed?.Invoke(this);return;
            }
            health=next;
            Changed?.Invoke(this);
            if (health <= 0f) Died?.Invoke(this, source);
        }

        public void Heal(float v) { if (IsDead || IsDowned) return; health = Mathf.Min(maxHealth, health + v); Changed?.Invoke(this); }
    }

}
