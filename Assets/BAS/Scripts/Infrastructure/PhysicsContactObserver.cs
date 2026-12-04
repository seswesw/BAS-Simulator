using System.Collections.Generic;
using UnityEngine;

namespace BAS.Infrastructure
{
    public sealed class PhysicsContactObserver : MonoBehaviour
    {
        readonly HashSet<Collider> contacts = new HashSet<Collider>();
        internal List<string> Beginnings;
        internal Collider Floor;
        internal int Count => contacts.Count;
        internal bool OnGround => contacts.Contains(Floor);

        void OnCollisionEnter(Collision hit)
        {
            var other = hit.collider;
            if (!contacts.Add(other)) return;
            // Each dynamic pair receives two callbacks. Only the lower ID reports it.
            if (other.attachedRigidbody && string.CompareOrdinal(name, other.name) > 0) return;
            Beginnings.Add($"Контакт: {name} / {other.name}");
        }

        void OnCollisionExit(Collision hit) => contacts.Remove(hit.collider);
    }
}
