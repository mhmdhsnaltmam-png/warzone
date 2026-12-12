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
        /// يمنع أي ضرر مؤقتاً (مثلاً أثناء قيادة المسيّرة).
        public bool Invulnerable;

        void Awake() { health = maxHealth; armor = maxArmor; }

        public void Init(float maxHp, float maxAr)
        {
            maxHealth = maxHp; maxArmor = maxAr; health = maxHp; armor = maxAr;
            Changed?.Invoke(this);
        }

        public void Damage(float amount, GameObject source = null)
        {
            if (IsDead || Invulnerable || amount <= 0f) return;
            float absorbed = Mathf.Min(armor, amount * .6f);
            armor -= absorbed;
            health = Mathf.Max(0f, health - (amount - absorbed));
            Changed?.Invoke(this);
            if (health <= 0f) Died?.Invoke(this, source);
        }

        public void Heal(float v) { if (IsDead) return; health = Mathf.Min(maxHealth, health + v); Changed?.Invoke(this); }
    }

}
