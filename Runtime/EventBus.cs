using System;
using System.Collections;
using System.Collections.Generic;

namespace Events.Runtime
{
    public class EventBus
    {
        private const int DefaultHistoryCapacity = 100;

        private readonly Dictionary<Type, EventData> _subscribers;
        private readonly HistoryView _historyView;

        private IEvent[] _historyBuffer;
        private int _historyCapacity;
        private int _historyCount;
        private int _historyHead;

        private ulong _nextBindingId;

        public EventBus()
        {
            _subscribers = new();
            SaveHistory = true;
            _historyCapacity = DefaultHistoryCapacity;
            _historyBuffer = new IEvent[_historyCapacity];
            _historyView = new HistoryView(this);
        }

        public event Action<Type, IEvent> OnTriggered;

        public bool SaveHistory { get; set; }

        public int MaxHistoryCount
        {
            get => _historyCapacity;
            set => ResizeHistory(value < 0 ? 0 : value);
        }

        public IReadOnlyList<IEvent> History => _historyView;

        public EventHandle Bind<T>(Action<T> action, int priority = 0) where T : IEvent
        {
            var type = typeof(T);

            if (!_subscribers.TryGetValue(type, out var data))
            {
                data = new EventData<T>();
                _subscribers[type] = data;
            }

            var binding = new Binding<T>
            {
                id = _nextBindingId++,
                action = action,
                priority = priority
            };

            ((EventData<T>)data).pendingSubscriptions.Add(binding);

            return new EventHandle { bindingId = binding.id, type = type };
        }

        public int Count()
        {
            return _subscribers.Count;
        }

        public List<T> GetHistory<T>() where T : IEvent
        {
            var result = new List<T>();
            GetHistory(result);
            return result;
        }

        public void GetHistory<T>(List<T> result) where T : IEvent
        {
            if (_historyCount == 0) return;

            var start = (_historyHead - _historyCount + _historyCapacity) % _historyCapacity;
            for (var i = 0; i < _historyCount; i++)
            {
                var ev = _historyBuffer[(start + i) % _historyCapacity];
                if (ev is T typed) result.Add(typed);
            }
        }

        public bool HasHistoryAny<T>() where T : IEvent
        {
            if (_historyCount == 0) return false;

            var start = (_historyHead - _historyCount + _historyCapacity) % _historyCapacity;
            for (var i = 0; i < _historyCount; i++)
            {
                if (_historyBuffer[(start + i) % _historyCapacity] is T) return true;
            }
            return false;
        }

        public int PendingSubscriberCount()
        {
            var total = 0;
            foreach (var data in _subscribers.Values)
            {
                total += data.PendingSubscriptionCount;
            }
            return total;
        }

        public void Trigger<T>() where T : IEvent, new()
        {
            Trigger(new T());
        }

        public void Trigger<T>(T e) where T : IEvent
        {
            var type = typeof(T);
            var hasSubscribers = _subscribers.TryGetValue(type, out var data);
            var saveHistory = SaveHistory && _historyCapacity > 0;
            var onTriggered = OnTriggered;

            // Handlers get the event as is; only history and OnTriggered need it boxed.
            if (saveHistory || onTriggered != null)
            {
                IEvent boxed = e;
                if (saveHistory) AddToHistory(boxed);
                onTriggered?.Invoke(type, boxed);
            }

            if (!hasSubscribers) return;

            var eventData = (EventData<T>)data;
            if (eventData.isDispatching)
            {
                // Recursive same-type Trigger from inside a handler: dispatch against the
                // current bindings without applying pending changes (would shift indices
                // in the outer iteration).
                eventData.Dispatch(e);
                return;
            }

            eventData.ApplyPendingSubscriptions();

            eventData.isDispatching = true;
            try
            {
                eventData.Dispatch(e);
            }
            finally
            {
                eventData.isDispatching = false;
                eventData.ApplyPendingUnsubscriptions();
                TryRemoveEmpty(type, eventData);
            }
        }

        public void Unbind(EventHandle handle)
        {
            var type = handle.type;
            if (type == null) return;

            if (!_subscribers.TryGetValue(type, out var eventData)) return;

            if (eventData.isDispatching)
            {
                eventData.pendingUnsubscriptions.Add(handle.bindingId);
                return;
            }

            eventData.Remove(handle.bindingId);

            TryRemoveEmpty(type, eventData);
        }

        private void TryRemoveEmpty(Type type, EventData eventData)
        {
            if (eventData.isDispatching) return;
            if (eventData.BindingCount != 0) return;
            if (eventData.PendingSubscriptionCount != 0) return;
            if (eventData.pendingUnsubscriptions.Count != 0) return;

            _subscribers.Remove(type);
        }

        private void AddToHistory(IEvent boxed)
        {
            _historyBuffer[_historyHead] = boxed;
            _historyHead = (_historyHead + 1) % _historyCapacity;
            if (_historyCount < _historyCapacity) _historyCount++;
        }

        private void ResizeHistory(int newCapacity)
        {
            if (newCapacity == _historyCapacity) return;

            if (newCapacity == 0)
            {
                _historyBuffer = Array.Empty<IEvent>();
                _historyCapacity = 0;
                _historyCount = 0;
                _historyHead = 0;
                return;
            }

            var newBuffer = new IEvent[newCapacity];
            var keep = _historyCount < newCapacity ? _historyCount : newCapacity;

            if (keep > 0)
            {
                var srcStart = (_historyHead - keep + _historyCapacity) % _historyCapacity;
                for (var i = 0; i < keep; i++)
                {
                    newBuffer[i] = _historyBuffer[(srcStart + i) % _historyCapacity];
                }
            }

            _historyBuffer = newBuffer;
            _historyCapacity = newCapacity;
            _historyCount = keep;
            _historyHead = keep == newCapacity ? 0 : keep;
        }

        private sealed class HistoryView : IReadOnlyList<IEvent>
        {
            private readonly EventBus _bus;

            public HistoryView(EventBus bus)
            {
                _bus = bus;
            }

            public int Count => _bus._historyCount;

            public IEvent this[int index]
            {
                get
                {
                    var count = _bus._historyCount;
                    if ((uint)index >= (uint)count)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }
                    var capacity = _bus._historyCapacity;
                    var start = (_bus._historyHead - count + capacity) % capacity;
                    return _bus._historyBuffer[(start + index) % capacity];
                }
            }

            public IEnumerator<IEvent> GetEnumerator()
            {
                var count = _bus._historyCount;
                if (count == 0) yield break;
                var capacity = _bus._historyCapacity;
                var start = (_bus._historyHead - count + capacity) % capacity;
                for (var i = 0; i < count; i++)
                {
                    yield return _bus._historyBuffer[(start + i) % capacity];
                }
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
