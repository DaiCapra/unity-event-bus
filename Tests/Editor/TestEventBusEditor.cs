using System;
using System.Collections.Generic;
using Events.Runtime;
using Events.Tests.Examples;
using NUnit.Framework;

namespace Events.Tests
{
    public class TestEventBusEditor
    {
        private bool _testA;
        private bool _testB;

        private EventBus _eventBus;

        [Test]
        public void CollectionModifiedException()
        {
            _eventBus.Bind<TestEvent>(_ =>
            {
                // This should not throw a CollectionModifiedException
                _eventBus.Bind<TestEvent>(TestEventBusFoo);
            });

            _eventBus.Trigger<TestEvent>();
        }

        [SetUp]
        public void Setup()
        {
            _eventBus = new();
        }

        [Test]
        public void Subscribe()
        {
            _eventBus.Bind<TestEvent>(TestEventBusFoo);
            Assert.AreEqual(_eventBus.Count(), 1);
            Assert.That(_eventBus.PendingSubscriberCount(), Is.EqualTo(1));
        }

        [Test]
        public void Trigger()
        {
            _eventBus.Bind<TestEvent>(TestEventBusFoo);

            _testA = false;

            _eventBus.Trigger<TestEvent>();
            Assert.True(_testA);
        }

        [Test]
        public void Priority()
        {
            var executionOrder = new List<int>();
    
            _eventBus.Bind<TestEvent>(_ => { executionOrder.Add(1); }, priority: 1);
            _eventBus.Bind<TestEvent>(_ => { executionOrder.Add(2); }, priority: 2);
            _eventBus.Bind<TestEvent>(_ => { executionOrder.Add(0); }, priority: 0);
    
            _eventBus.Trigger(new TestEvent());
            Assert.That(executionOrder, Is.EqualTo(new List<int> { 2, 1, 0 }));
        }

        [Test]
        public void Unsubscribe()
        {
            var handle = _eventBus.Bind<TestEvent>(TestEventBusFoo);

            _testA = false;

            _eventBus.Trigger<TestEvent>();
            Assert.True(_testA);

            _testA = false;

            _eventBus.Unbind(handle);
            _eventBus.Trigger<TestEvent>();
            Assert.False(_testA);
        }

        [Test]
        public void UnsubscribePending()
        {
            var handle = _eventBus.Bind<TestEvent>(TestEventBusFoo);
            Assert.That(_eventBus.PendingSubscriberCount(), Is.EqualTo(1));

            _eventBus.Unbind(handle);
            Assert.That(_eventBus.PendingSubscriberCount(), Is.EqualTo(0));
        }

        [Test]
        public void HistoryDoesNotExceedMaxCount()
        {
            _eventBus.MaxHistoryCount = 3;

            _eventBus.Trigger<TestEvent>();
            _eventBus.Trigger<TestEvent>();
            _eventBus.Trigger<TestEvent>();
            _eventBus.Trigger<TestEvent>();

            Assert.That(_eventBus.History.Count, Is.EqualTo(3));
        }

        [Test]
        public void HistoryRemovesOldestWhenFull()
        {
            _eventBus.MaxHistoryCount = 2;

            var first = new TestEvent { Id = 1 };
            var second = new TestEvent { Id = 2 };
            var third = new TestEvent { Id = 3 };

            _eventBus.Trigger(first);
            _eventBus.Trigger(second);
            _eventBus.Trigger(third);

            var history = _eventBus.GetHistory<TestEvent>();
            Assert.That(history[0].Id, Is.EqualTo(2));
            Assert.That(history[1].Id, Is.EqualTo(3));
        }

        [Test]
        public void Trigger_HandlerUnbindsSelf_DoesNotThrow()
        {
            EventHandle handle = default;
            var fireCount = 0;
            handle = _eventBus.Bind<TestEvent>(_ =>
            {
                fireCount++;
                _eventBus.Unbind(handle);
            });

            Assert.DoesNotThrow(() => _eventBus.Trigger<TestEvent>());
            _eventBus.Trigger<TestEvent>();

            Assert.That(fireCount, Is.EqualTo(1));
        }

        [Test]
        public void Trigger_HandlerTriggersSameType_DoesNotThrow()
        {
            var fireCount = 0;
            var didRecurse = false;
            _eventBus.Bind<TestEvent>(_ =>
            {
                fireCount++;
                if (didRecurse) return;
                didRecurse = true;
                _eventBus.Trigger<TestEvent>();
            });

            Assert.DoesNotThrow(() => _eventBus.Trigger<TestEvent>());
            Assert.That(fireCount, Is.EqualTo(2));
        }

        [Test]
        public void Trigger_HandlerBindsAndTriggersSameType_DoesNotThrow()
        {
            var didBind = false;
            _eventBus.Bind<TestEvent>(_ =>
            {
                if (didBind) return;
                didBind = true;
                _eventBus.Bind<TestEvent>(_ => { });
                _eventBus.Trigger<TestEvent>();
            });

            Assert.DoesNotThrow(() => _eventBus.Trigger<TestEvent>());
        }

        [Test]
        public void Unbind_StaleHandleAfterRebind_DoesNotUnbindNewBinding()
        {
            var stale = _eventBus.Bind<TestEvent>(_ => { });
            _eventBus.Unbind(stale);

            var fired = false;
            _eventBus.Bind<TestEvent>(_ => fired = true);

            _eventBus.Unbind(stale);

            _eventBus.Trigger<TestEvent>();
            Assert.True(fired);
        }

        [Test]
        public void History_RingBuffer_OrderPreservedAfterOverflow()
        {
            _eventBus.MaxHistoryCount = 3;
            for (var i = 0; i < 5; i++)
            {
                _eventBus.Trigger(new TestEvent { Id = i });
            }

            var history = _eventBus.GetHistory<TestEvent>();
            Assert.That(history.Count, Is.EqualTo(3));
            Assert.That(history[0].Id, Is.EqualTo(2));
            Assert.That(history[1].Id, Is.EqualTo(3));
            Assert.That(history[2].Id, Is.EqualTo(4));
        }

        [Test]
        public void GetHistory_WithProvidedBuffer_AppendsWithoutClearing()
        {
            var buffer = new List<TestEvent> { new() { Id = 99 } };

            _eventBus.Trigger(new TestEvent { Id = 1 });
            _eventBus.Trigger(new TestEvent { Id = 2 });

            _eventBus.GetHistory(buffer);

            Assert.That(buffer.Count, Is.EqualTo(3));
            Assert.That(buffer[0].Id, Is.EqualTo(99));
            Assert.That(buffer[1].Id, Is.EqualTo(1));
            Assert.That(buffer[2].Id, Is.EqualTo(2));
        }

        [Test]
        public void OnTriggered_FiresWithTypeAndInstance()
        {
            Type capturedType = null;
            IEvent capturedEvent = null;
            var fireCount = 0;
            _eventBus.OnTriggered += (t, e) =>
            {
                capturedType = t;
                capturedEvent = e;
                fireCount++;
            };

            _eventBus.Trigger(new TestEvent { Id = 7 });

            Assert.That(fireCount, Is.EqualTo(1));
            Assert.That(capturedType, Is.EqualTo(typeof(TestEvent)));
            Assert.That(capturedEvent, Is.InstanceOf<TestEvent>());
            Assert.That(((TestEvent)capturedEvent).Id, Is.EqualTo(7));
        }

        [Test]
        public void OnTriggered_FiresEvenWithNoSubscribers()
        {
            var fireCount = 0;
            _eventBus.OnTriggered += (_, _) => fireCount++;

            _eventBus.Trigger<TestEvent>();

            Assert.That(fireCount, Is.EqualTo(1));
        }

        [Test]
        public void OnTriggered_FiresForEveryTrigger()
        {
            var types = new List<Type>();
            _eventBus.OnTriggered += (t, _) => types.Add(t);

            _eventBus.Trigger<TestEvent>();
            _eventBus.Trigger<TestEvent>();
            _eventBus.Trigger<TestEvent>();

            Assert.That(types.Count, Is.EqualTo(3));
        }

        [Test]
        public void OnTriggered_NotCalledAfterUnsubscribe()
        {
            var fireCount = 0;
            Action<Type, IEvent> handler = (_, _) => fireCount++;
            _eventBus.OnTriggered += handler;
            _eventBus.Trigger<TestEvent>();

            _eventBus.OnTriggered -= handler;
            _eventBus.Trigger<TestEvent>();

            Assert.That(fireCount, Is.EqualTo(1));
        }

        [Test]
        public void Trigger_With_Listener_And_No_History_Does_Not_Box()
        {
            _eventBus.SaveHistory = false;
            var sum = 0;
            _eventBus.Bind<TestEvent>(e => sum += e.Id);
            _eventBus.Trigger(new TestEvent { Id = 1 });

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
            {
                _eventBus.Trigger(new TestEvent { Id = 1 });
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(sum, Is.EqualTo(101));
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void History_Still_Records_Struct_Events()
        {
            _eventBus.Bind<TestEvent>(_ => { });
            _eventBus.Trigger(new TestEvent { Id = 7 });

            var history = _eventBus.GetHistory<TestEvent>();

            Assert.That(history.Count, Is.EqualTo(1));
            Assert.That(history[0].Id, Is.EqualTo(7));
        }

        private void TestEventBusFoo(TestEvent obj)
        {
            _testA = true;
        }
    }
}