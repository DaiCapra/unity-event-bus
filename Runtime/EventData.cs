using System.Collections.Generic;

namespace Events.Runtime
{
    public class EventData
    {
        public readonly List<Binding> bindings = new();
        public readonly List<Binding> pendingSubscriptions = new();
        public readonly List<ulong> pendingUnsubscriptions = new();
        public bool isDispatching;

        public bool Remove(List<Binding> list, ulong id)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].id == id)
                {
                    list.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }
    }
}
