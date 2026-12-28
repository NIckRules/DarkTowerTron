using System;
using NUnit.Framework;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Systems.Stats;

namespace DarkTowerTron.Tests.EditMode
{
    public class ServiceLocatorAndStatsTests
    {
        private interface IDummyTestService : IGameService { }
        private class DummyTestService : IDummyTestService { }

        [TearDown]
        public void TearDown()
        {
            if (ServiceLocator.TryGet<IDummyTestService>(out var dummy))
            {
                ServiceLocator.Unregister<IDummyTestService>(dummy);
            }
        }

        [Test]
        public void ServiceLocator_TryGet_ReturnsFalseWithoutThrowing_WhenUnregistered()
        {
            Assert.IsFalse(ServiceLocator.TryGet<IDummyTestService>(out var service));
            Assert.IsNull(service);
            Assert.Throws<Exception>(() => ServiceLocator.Get<IDummyTestService>());
        }

        [Test]
        public void ServiceLocator_Register_TryGet_AndUnregister_WorkCleanly()
        {
            var instance = new DummyTestService();
            ServiceLocator.Register<IDummyTestService>(instance);

            Assert.IsTrue(ServiceLocator.TryGet<IDummyTestService>(out var resolved));
            Assert.AreSame(instance, resolved);

            ServiceLocator.Unregister<IDummyTestService>(instance);
            Assert.IsFalse(ServiceLocator.TryGet<IDummyTestService>(out var afterUnregister));
            Assert.IsNull(afterUnregister);
        }

        [Test]
        public void ModifiableStat_AppliesAdditiveAndMultiplicativeModifiers()
        {
            var stat = new ModifiableStat(10f);
            Assert.AreEqual(10f, stat.Value, 1e-4f);

            stat.AddModifier(5f);
            Assert.AreEqual(15f, stat.Value, 1e-4f);

            stat.AddMultiplier(0.5f);
            Assert.AreEqual(22.5f, stat.Value, 1e-4f);

            stat.Reset();
            Assert.AreEqual(10f, stat.Value, 1e-4f);
        }
    }
}
