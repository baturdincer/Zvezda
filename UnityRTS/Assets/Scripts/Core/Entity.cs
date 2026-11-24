using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>Base class of everything that lives on the map: units, buildings, resource deposits.</summary>
    public abstract class Entity : NetworkBehaviour
    {
        [Networked] public int EntityId { get; set; }
        [Networked] public int OwnerIndex { get; set; }      // -1 = neutral
        [Networked] public int TypeIndex { get; set; }
        [Networked] public float Hp { get; set; }
        [Networked] public float MaxHp { get; set; }
        /// <summary>
        /// Replicated position. The prefabs carry no NetworkTransform, so this property is how every
        /// peer learns where an entity is (units update it each tick; buildings and deposits set it once).
        /// </summary>
        [Networked] public Vector3 NetPos { get; set; }

        public bool IsSpawned { get; private set; }
        /// <summary>Height of the model above the ground; used to place the health bar.</summary>
        public float VisualHeight { get; private set; } = 1f;
        public bool Alive => IsSpawned && !dying && Hp > 0f;
        public bool VisibleToLocal { get; private set; } = true;
        public bool IsMine => PlayerAgent.Local != null && OwnerIndex == PlayerAgent.Local.PlayerIndex;

        public abstract string ArmorClass { get; }
        public abstract float Radius { get; }
        public abstract float Sight { get; }
        public abstract string DisplayName { get; }
        public abstract string TypeId { get; }

        protected GameObject visualRoot;
        protected Renderer[] renderers;
        GameObject selectionRing;
        bool dying;
        int registeredId;

        public override void Spawned()
        {
            GameDatabase.EnsureLoaded();
            IsSpawned = true;
            transform.position = NetPos;
            registeredId = EntityId;
            World.Register(this);
            visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(transform, false);
            BuildVisual();
            renderers = visualRoot.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers) VisualHeight = Mathf.Max(VisualHeight, r.bounds.max.y - transform.position.y);
            selectionRing = Visuals.Ring(transform, Radius + 0.25f);
            selectionRing.SetActive(false);
            OnSpawned();
            // Fog of war applies from the very first frame: an enemy spawning out of sight is never drawn.
            if (FogOfWar.Instance != null) { VisibleToLocal = true; FogOfWar.Instance.Apply(this); }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            IsSpawned = false;
            World.Unregister(this, registeredId);
            OnDespawned();
        }

        protected abstract void BuildVisual();
        protected virtual void OnSpawned() { }
        protected virtual void OnDespawned() { }

        public void SetSelected(bool selected)
        {
            if (selectionRing != null) selectionRing.SetActive(selected && VisibleToLocal);
        }

        public void SetVisible(bool visible)
        {
            if (VisibleToLocal == visible || renderers == null) return;
            VisibleToLocal = visible;
            foreach (var r in renderers) if (r != null) r.enabled = visible;
            if (!visible && selectionRing != null) selectionRing.SetActive(false);
        }

        /// <summary>Host only.</summary>
        public virtual void ApplyDamage(float amount, Entity attacker)
        {
            if (!HasStateAuthority || !Alive) return;
            Hp = Mathf.Max(0f, Hp - amount);
            if (Hp <= 0f) { MissionSystem.Killed(attacker, this); Kill(); }
        }

        /// <summary>Host only. The actual despawn happens at the start of the next tick.</summary>
        public void Kill()
        {
            if (!HasStateAuthority || dying) return;
            dying = true;
            Hp = 0f;
            OnKilled();
            World.DeathQueue.Add(this);
        }

        protected virtual void OnKilled() { }

        protected Color TeamColor => Visuals.TeamColor(OwnerIndex);
    }
}
