using System;

namespace Events.Runtime
{
    public struct Binding<T> : IEquatable<Binding<T>> where T : IEvent
    {
        public Action<T> action;
        public ulong id;
        public int priority;

        public bool Equals(Binding<T> other)
        {
            return id == other.id;
        }

        public override bool Equals(object obj)
        {
            return obj is Binding<T> other && Equals(other);
        }

        public override int GetHashCode()
        {
            return id.GetHashCode();
        }
    }
}
