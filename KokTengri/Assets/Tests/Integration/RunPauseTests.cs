using System.Collections.Generic;
using System.Reflection;
using KokTengri.Core;
using KokTengri.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace KokTengri.Tests.Integration
{
    /// <summary>
    /// Tests for the level-up pause contract: Run Manager is the pause authority, system pauses are not
    /// dropped by the debounce window, and enemy contact damage stops while the run is paused.
    /// EditMode does not run OnEnable, so private handlers are invoked through reflection.
    /// </summary>
    [TestFixture]
    public sealed class RunPauseTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<Object> _createdObjects = new();
        private readonly List<RunPauseEvent> _pauseEvents = new();
        private readonly List<PlayerDamagedEvent> _playerDamagedEvents = new();

        [SetUp]
        public void SetUp()
        {
            EventBus.Reset();
            _pauseEvents.Clear();
            _playerDamagedEvents.Clear();
            EventBus.Subscribe<RunPauseEvent>(e => _pauseEvents.Add(e));
            EventBus.Subscribe<PlayerDamagedEvent>(e => _playerDamagedEvents.Add(e));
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
        public void PauseAndResume_IgnoringDebounce_AllowStackedLevelUpPauseRightAfterResume()
        {
            RunManager runManager = CreateStartedRunManager();

            runManager.PauseRun(true);
            Assert.That(runManager.State, Is.EqualTo(RunLifecycleState.Paused));

            runManager.ResumeRun(true);
            Assert.That(runManager.State, Is.EqualTo(RunLifecycleState.Active));

            runManager.PauseRun(true);
            Assert.That(runManager.State, Is.EqualTo(RunLifecycleState.Paused));
            Assert.That(_pauseEvents.Count, Is.EqualTo(3));
            Assert.That(_pauseEvents[2].IsPaused, Is.True);
        }

        [Test]
        public void ManualResume_InsideDebounceWindow_IsIgnored()
        {
            RunManager runManager = CreateStartedRunManager();

            runManager.PauseRun();
            runManager.ResumeRun();

            Assert.That(runManager.State, Is.EqualTo(RunLifecycleState.Paused));
            Assert.That(_pauseEvents.Count, Is.EqualTo(1));
        }

        [Test]
        public void EnemyContact_WhileRunPaused_DoesNotDamagePlayer()
        {
            EnemyHealth enemy = CreateEnemy();
            Collider2D playerCollider = CreatePlayerCollider();

            InvokePrivate(enemy, "HandleRunPause", new RunPauseEvent(true, 1f));
            InvokePrivate(enemy, "OnTriggerStay2D", playerCollider);

            Assert.That(_playerDamagedEvents, Is.Empty);

            InvokePrivate(enemy, "HandleRunPause", new RunPauseEvent(false, 1f));
            InvokePrivate(enemy, "OnTriggerStay2D", playerCollider);

            Assert.That(_playerDamagedEvents.Count, Is.EqualTo(1));
        }

        private RunManager CreateStartedRunManager()
        {
            GameObject runManagerObject = new GameObject("RunManager");
            _createdObjects.Add(runManagerObject);
            RunManager runManager = runManagerObject.AddComponent<RunManager>();

            RunManagerConfigSO runManagerConfig = ScriptableObject.CreateInstance<RunManagerConfigSO>();
            EconomyConfigSO economyConfig = ScriptableObject.CreateInstance<EconomyConfigSO>();
            _createdObjects.Add(runManagerConfig);
            _createdObjects.Add(economyConfig);

            SetField(runManager, "_runManagerConfig", runManagerConfig);
            SetField(runManager, "_economyConfig", economyConfig);

            runManager.StartRun("hero", "class", 1);
            Assert.That(runManager.State, Is.EqualTo(RunLifecycleState.Active));
            return runManager;
        }

        private EnemyHealth CreateEnemy()
        {
            EnemyDefinitionSO definition = ScriptableObject.CreateInstance<EnemyDefinitionSO>();
            _createdObjects.Add(definition);

            GameObject enemyObject = new GameObject("Enemy");
            _createdObjects.Add(enemyObject);
            EnemyHealth enemy = enemyObject.AddComponent<EnemyHealth>();
            enemy.Initialize(definition, 1f, 1f, false, 1f);
            return enemy;
        }

        private Collider2D CreatePlayerCollider()
        {
            GameObject playerObject = new GameObject("Player");
            _createdObjects.Add(playerObject);
            playerObject.AddComponent<PlayerMovement>();
            return playerObject.AddComponent<BoxCollider2D>();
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
    }
}
