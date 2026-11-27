using System.Collections.Generic;

namespace Events.Runtime
{
    public class PriorityComparer<T> : IComparer<Binding<T>> where T : IEvent
    {
        public static readonly PriorityComparer<T> Instance = new();

        public int Compare(Binding<T> x, Binding<T> y)
        {
            var priorityComparison = y.priority.CompareTo(x.priority);
            return priorityComparison != 0
                ? priorityComparison
                : x.id.CompareTo(y.id);
        }
    }
}
