using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    // Field-specific restoration. Never destroy native widgets, anchors, or shared assets.
    internal sealed class UIOwnership
    {
        private interface IValue { bool Alive { get; } void Restore(); }
        private sealed class Value<T> : IValue
        {
            public UnityEngine.Object Object;
            public Func<T> Get;
            public Action<T> Set;
            public T Before, Last;
            public bool Alive { get { return Object; } }
            public void Restore() { if (Alive && EqualityComparer<T>.Default.Equals(Get(), Last)) Set(Before); }
        }
        private readonly Dictionary<string, IValue> values = new Dictionary<string, IValue>();
        public int Count { get { return values.Count; } }

        public void Set<T>(UnityEngine.Object target, string field, Func<T> get, Action<T> set, T desired, bool nativeWriterJustRan = false)
        {
            if (!target) return;
            var key = target.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + field;
            IValue existing;
            Value<T> value;
            if (values.TryGetValue(key, out existing))
            {
                value = (Value<T>)existing;
                // A different writer superseded us. Keep its value until this transaction ends.
                if (!value.Alive || (!nativeWriterJustRan && !EqualityComparer<T>.Default.Equals(get(), value.Last))) return;
            }
            else
            {
                var before = get();
                if (EqualityComparer<T>.Default.Equals(before, desired)) return;
                value = new Value<T> { Object = target, Get = get, Set = set, Before = before, Last = before };
                values.Add(key, value);
            }
            set(desired);
            value.Last = desired;
        }
        public void Restore()
        {
            var errors = new List<Exception>();
            var snapshot = new List<IValue>(values.Values);
            values.Clear();
            foreach (var value in snapshot)
                try { value.Restore(); } catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0) throw new AggregateException("UI restoration failed.", errors);
        }
        public void Prune()
        {
            var dead = new List<string>();
            foreach (var pair in values) if (!pair.Value.Alive) dead.Add(pair.Key);
            foreach (var key in dead) values.Remove(key);
        }
    }
}
