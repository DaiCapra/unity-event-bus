using System.Collections.Generic;

namespace Events.Runtime
{
    // Subscribers of one event type. The typed subclass holds the handlers, so a
    // Trigger can call them with the event itself instead of a boxed copy.
    public abstract class EventData
    {
        public readonly List<ulong> pendingUnsubscriptions = new();
        public bool isDispatching;

        public abstract int BindingCount { get; }
        public abstract int PendingSubscriptionCount { get; }

        public abstract void Remove(ulong id);
        public abstract void ApplyPendingSubscriptions();

        public void ApplyPendingUnsubscriptions()
        {
            var count = pendingUnsubscriptions.Count;
            if (count == 0) return;

            for (var i = 0; i < count; i++)
            {
                Remove(pendingUnsubscriptions[i]);
            }
            pendingUnsubscriptions.Clear();
        }
    }

    public sealed class EventData<T> : EventData where T : IEvent
    {
        public readonly List<Binding<T>> bindings = new();
        public readonly List<Binding<T>> pendingSubscriptions = new();

        public override int BindingCount => bindings.Count;
        public override int PendingSubscriptionCount => pendingSubscriptions.Count;

        public override void Remove(ulong id)
        {
            Remove(bindings, id);
            Remove(pendingSubscriptions, id);
        }

        public override void ApplyPendingSubscriptions()
        {
            var count = pendingSubscriptions.Count;
            if (count == 0) return;

            for (var i = 0; i < count; i++)
            {
                var binding = pendingSubscriptions[i];
                var index = bindings.BinarySearch(binding, PriorityComparer<T>.Instance);
                if (index < 0) index = ~index;
                bindings.Insert(index, binding);
            }
            pendingSubscriptions.Clear();
        }

        public void Dispatch(T e)
        {
            var count = bindings.Count;
            for (var i = 0; i < count; i++)
            {
                bindings[i].action.Invoke(e);
            }
        }

        private static void Remove(List<Binding<T>> list, ulong id)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].id == id)
                {
                    list.RemoveAt(i);
                    return;
                }
            }
        }
    }
}
