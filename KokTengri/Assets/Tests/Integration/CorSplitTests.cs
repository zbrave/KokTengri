using System.Collections.Generic;
using System.Reflection;
using KokTengri.Core;
using KokTengri.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace KokTengri.Tests.Integration
{
    /// <summary>
    /// Tests for the Çor split rules: a Çor splits once, halves do not split again,
    /// halves derive HP from the parent and grant half XP.
    /// EditMode does not run OnEnable, so XPLeveling handlers are invoked through reflection.
    /// </summary>
    [TestFixture]
    public sealed class CorSplitTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<Object> _createdObjects = new();
        private readonly List<CorSplitRequestedEvent> _splitRequests = new();
        private readonly List<EnemyDeathEvent> _deaths = new();
        private EnemyDefinitionSO _corDefinition;

        [SetUp]
        public void SetUp()
        {
            EventBus.Reset();
            _splitRequests.Clear();
            _deaths.Clear();
            EventBus.Subscribe<CorSplitRequestedEvent>(e => _splitRequests.Add(e));
            EventBus.Subscribe<EnemyDeathEvent>(e => _deaths.Add(e));

            _corDefinition = ScriptableObject.CreateInstance<EnemyDefinitionSO>();
            _createdObjects.Add(_corDefinition);
            SetBackingField(_corDefinition, nameof(EnemyDefinitionSO.Type), EnemyType.Cor);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
            EventBus.Reset();
        }

        [Test]
        public void CorDeath_OriginalCor_RequestsSplitWithParentHpMultiplier()
        {
            EnemyHealth cor = CreateEnemy();
            cor.Initialize(_corDefinition, 1.5f, 1f, false, 30f);

            cor.TakeDamage(cor.MaxHp + 1f, ElementType.Od);

            Assert.That(_splitRequests.Count, Is.EqualTo(1));
            Assert.That(_splitRequests[0].ParentHpMultiplier, Is.EqualTo(1.5f));
            Assert.That(_deaths.Count, Is.EqualTo(1));
            Assert.That(_deaths[0].IsSplitHalf, Is.False);
        }

        [Test]
        public void CorDeath_SplitHalf_DoesNotSplitAgainAndIsFlaggedInDeathEvent()
        {
            EnemyHealth half = CreateEnemy();
            half.Initialize(_corDefinition, 0.75f, 1f, false, 30f, isSplitHalf: true);

            half.TakeDamage(half.MaxHp + 1f, ElementType.Od);

            Assert.That(_splitRequests, Is.Empty);
            Assert.That(_deaths.Count, Is.EqualTo(1));
            Assert.That(_deaths[0].IsSplitHalf, Is.True);
        }

        [Test]
        public void SplitHalf_InitializedFromParentMultiplier_HasRatioOfParentMaxHp()
        {
            EnemyHealth parent = CreateEnemy();
            parent.Initialize(_corDefinition, 1.5f, 1f, true, 30f);
            float parentMaxHp = parent.MaxHp;
            parent.TakeDamage(parentMaxHp + 1f, ElementType.Od);
            CorSplitRequestedEvent request = _splitRequests[0];

            EnemyHealth half = CreateEnemy();
            half.Initialize(_corDefinition, request.ParentHpMultiplier * request.SplitHpRatio, 1f, request.IsElite, request.RunTime, isSplitHalf: true);

            Assert.That(half.MaxHp, Is.EqualTo(parentMaxHp * _corDefinition.CorSplitHpRatio).Within(0.0001f));
            Assert.That(half.IsSplitHalf, Is.True);
        }

        [Test]
        public void OnPoolReturn_ClearsSplitHalfFlag()
        {
            EnemyHealth half = CreateEnemy();
            half.Initialize(_corDefinition, 1f, 1f, false, 0f, isSplitHalf: true);

            half.OnPoolReturn();

            Assert.That(half.IsSplitHalf, Is.False);
        }

        [Test]
        public void XpReward_SplitHalfDeath_GrantsHalfOfCorXp()
        {
            XPLeveling originalXp = CreateXpLeveling();
            XPLeveling halfXp = CreateXpLeveling();

            InvokePrivate(originalXp, "HandleEnemyDeath", new EnemyDeathEvent(1, EnemyType.Cor, Vector3.zero, false, 10f));
            InvokePrivate(halfXp, "HandleEnemyDeath", new EnemyDeathEvent(2, EnemyType.Cor, Vector3.zero, false, 10f, isSplitHalf: true));

            Assert.That(originalXp.TotalXpAccumulated, Is.EqualTo(_corDefinition.XpReward));
            Assert.That(halfXp.TotalXpAccumulated, Is.EqualTo(_corDefinition.XpReward * 0.5f).Within(0.0001f));
        }

        private EnemyHealth CreateEnemy()
        {
            GameObject enemyObject = new GameObject("Cor");
            _createdObjects.Add(enemyObject);
            return enemyObject.AddComponent<EnemyHealth>();
        }

        private XPLeveling CreateXpLeveling()
        {
            GameObject xpObject = new GameObject("XPLeveling");
            _createdObjects.Add(xpObject);
            XPLeveling xpLeveling = xpObject.AddComponent<XPLeveling>();

            XPConfigSO xpConfig = ScriptableObject.CreateInstance<XPConfigSO>();
            _createdObjects.Add(xpConfig);

            SetField(xpLeveling, "_xpConfig", xpConfig);
            SetField(xpLeveling, "_enemyDefinitions", new[] { _corDefinition });
            InvokePrivate(xpLeveling, "HandleRunStart", new RunStartEvent(1, "hero", "class", 1));
            return xpLeveling;
        }

        private static void InvokePrivate(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, PrivateInstance);
            Assert.That(method, Is.Not.Null, methodName);
            method.Invoke(target, arguments);
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, PrivateInstance);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(target, value);
        }

        private static void SetBackingField(object target, string propertyName, object value)
        {
            SetField(target, $"<{propertyName}>k__BackingField", value);
        }
    }
}
