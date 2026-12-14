using System.Collections.Generic;
using System.Reflection;
using KokTengri.Core;
using KokTengri.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace KokTengri.Tests.Integration
{
    /// <summary>
    /// Tests for PlayerMovement knockback handling. EditMode does not run Awake/OnEnable,
    /// so the serialized configs are assigned and the damage handler is invoked through reflection.
    /// </summary>
    [TestFixture]
    public sealed class PlayerMovementKnockbackTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<Object> _createdObjects = new();
        private PlayerMovement _movement;
        private PlayerCombatConfigSO _combatConfig;

        [SetUp]
        public void SetUp()
        {
            EventBus.Reset();

            GameObject player = new GameObject("Player");
            _createdObjects.Add(player);
            _movement = player.AddComponent<PlayerMovement>();

            _combatConfig = ScriptableObject.CreateInstance<PlayerCombatConfigSO>();
            PlayerMovementConfigSO movementConfig = ScriptableObject.CreateInstance<PlayerMovementConfigSO>();
            _createdObjects.Add(_combatConfig);
            _createdObjects.Add(movementConfig);

            SetField("_combatConfig", _combatConfig);
            SetField("_config", movementConfig);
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
        public void HandlePlayerDamaged_FirstHit_StartsKnockback()
        {
            SendDamage(sourceId: 0);

            Assert.That(_movement.CurrentState, Is.EqualTo(MovementState.Knockback));
            Assert.That(GetField<float>("_knockbackTimeRemaining"), Is.EqualTo(_combatConfig.KnockbackDurationSeconds));
        }

        [Test]
        public void HandlePlayerDamaged_HitDuringKnockback_DoesNotRestartOrRedirectKnockback()
        {
            SendDamage(sourceId: 0);
            Vector2 firstDisplacement = GetField<Vector2>("_knockbackDisplacement");

            const float partiallyElapsedKnockback = 0.05f;
            SetField("_knockbackTimeRemaining", partiallyElapsedKnockback);
            SetField("_lastValidDirection", Vector2.up);

            SendDamage(sourceId: 0);

            Assert.That(GetField<float>("_knockbackTimeRemaining"), Is.EqualTo(partiallyElapsedKnockback));
            Assert.That(GetField<Vector2>("_knockbackDisplacement"), Is.EqualTo(firstDisplacement));
            Assert.That(_movement.CurrentState, Is.EqualTo(MovementState.Knockback));
        }

        [Test]
        public void TickTimers_AfterKnockbackWithRepeatedHits_EntersInvincibility()
        {
            SendDamage(sourceId: 0);
            SendDamage(sourceId: 0);

            InvokePrivate("TickTimers", _combatConfig.KnockbackDurationSeconds + 0.01f);
            InvokePrivate("EvaluateMovementState");

            Assert.That(_movement.IsInvincible, Is.True);
            Assert.That(_movement.CurrentState, Is.EqualTo(MovementState.Invincible));
        }

        private void SendDamage(int sourceId)
        {
            InvokePrivate("HandlePlayerDamaged", new PlayerDamagedEvent(5, 95, 100, sourceId, 1f));
        }

        private void InvokePrivate(string methodName, params object[] arguments)
        {
            MethodInfo method = typeof(PlayerMovement).GetMethod(methodName, PrivateInstance);
            Assert.That(method, Is.Not.Null, methodName);
            method.Invoke(_movement, arguments);
        }

        private void SetField(string fieldName, object value)
        {
            FieldInfo field = typeof(PlayerMovement).GetField(fieldName, PrivateInstance);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(_movement, value);
        }

        private T GetField<T>(string fieldName)
        {
            FieldInfo field = typeof(PlayerMovement).GetField(fieldName, PrivateInstance);
            Assert.That(field, Is.Not.Null, fieldName);
            return (T)field.GetValue(_movement);
        }
    }
}
