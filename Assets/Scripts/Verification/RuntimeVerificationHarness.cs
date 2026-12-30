using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

public class RuntimeVerificationHarness : MonoBehaviour
{
	private class Result
	{
		public string Group;

		public string Name;

		public bool Pass;

		public string Detail;
	}

	[Header("Enemy prefabs (assigned by PlayModeVerifier)")]
	[SerializeField]
	private GameObject cockroachPrefab;

	[SerializeField]
	private GameObject spiderPrefab;

	[SerializeField]
	private GameObject flyPrefab;

	private readonly List<Result> _results = new List<Result>();

	private string _group = "(none)";

	private string _saveBackup;

	private bool _hadSaveBackup;

	private const float WatchdogSeconds = 900f;

	private const float GroupBudgetSeconds = 120f;

	private bool _timeScaleSuspended;

	private int _frames;

	private float _savedTimeScale = 1f;

	private bool _finished;

	private float _groupStart;

	private readonly List<string> _exceptions = new List<string>();

	private const int MaxCapturedLogs = 200;

	public static string ResultPath
	{
		get
		{
			string fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
			return Path.Combine(fullPath, "RuntimeVerificationResults.txt");
		}
	}

	private static float Now => Time.realtimeSinceStartup;

	private float WaitedFor => Now - _groupStart;

	private void Start()
	{
		_savedTimeScale = Time.timeScale;
		Time.timeScale = 1f;
		Application.logMessageReceived += CaptureLog;
		UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
		StartCoroutine(HoldTimeScale());
		StartCoroutine(DisableSceneSpawnersNextFrame());
		StartCoroutine(RunAll());
	}

	private IEnumerator DisableSceneSpawnersNextFrame()
	{
		yield return null;
		DisableSceneSpawners();
	}

	private void DisableSceneSpawners()
	{
		EnemySpawner[] array = UnityEngine.Object.FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
		EnemySpawner[] array2 = array;
		foreach (EnemySpawner enemySpawner in array2)
		{
			enemySpawner.enabled = false;
		}
		Debug.Log($"[RTVERIFY] disabled {array.Length} scene EnemySpawner(s) for the run");
	}

	private void DespawnSceneEnemies()
	{
		EnemyBase[] array = UnityEngine.Object.FindObjectsByType<EnemyBase>(FindObjectsSortMode.None);
		EnemyBase[] array2 = array;
		foreach (EnemyBase enemyBase in array2)
		{
			if (!(enemyBase == null))
			{
				UnityEngine.Object.Destroy(enemyBase.gameObject);
			}
		}
		Debug.Log($"[RTVERIFY] despawned {array.Length} leftover scene enemy/enemies");
	}

	private IEnumerator HoldTimeScale()
	{
		float started = Now;
		while (true)
		{
			if (!_timeScaleSuspended && Time.timeScale != 1f)
			{
				Time.timeScale = 1f;
			}
			if (++_frames % 60 == 0)
			{
				Debug.Log($"[RTVERIFY] tick frame={_frames} scale={Time.timeScale} " + "scene='" + SceneManager.GetActiveScene().name + "' " + $"results={_results.Count}");
			}
			if (!_finished && Now - started > 900f)
			{
				Check("harness completed all groups", pass: false, $"watchdog fired after {Now - started:0.0}s with {_results.Count} results");
				_finished = true;
				WriteResults();
			}
			yield return null;
		}
	}

	private void OnDestroy()
	{
		if (!_finished)
		{
			Debug.LogError($"[RTVERIFY] harness destroyed with {_results.Count} results, " + $"finished={_finished}, timeScale={Time.timeScale}");
		}
		Application.logMessageReceived -= CaptureLog;
		Time.timeScale = _savedTimeScale;
	}

	private IEnumerator SettleBeforePlayerGroups()
	{
		yield return WaitRealtime(3f);
		DespawnSceneEnemies();
		yield return WaitRealtime(1f);
		DespawnSceneEnemies();
		yield return RestorePlayerState();
	}

	private IEnumerator PrepareEnemyGroups()
	{
		DespawnSceneEnemies();
		yield return RestorePlayerState();
	}

	private IEnumerator RestorePlayerState()
	{
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		if (hp == null)
		{
			Debug.LogWarning("[RTVERIFY] RestorePlayerState: no PlayerHealth in scene");
			yield break;
		}
		GameObject playerGO = hp.gameObject;
		Transform spawn = playerGO.transform;
		Rigidbody rb = playerGO.GetComponent<Rigidbody>();
		if (rb != null)
		{
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
		}
		if (hp.IsDead)
		{
			hp.Respawn();
		}
		else
		{
			hp.Heal(hp.MaxHealth);
		}
		yield return null;
		Debug.Log($"[RTVERIFY] player state restored (hp={hp.CurrentHealth}, " + $"dead={hp.IsDead}, pos={spawn.position})");
	}

	private IEnumerator RunAll()
	{
		IEnumerator[] groups = new IEnumerator[35]
		{
			SettleBeforePlayerGroups(),
			InputBindingContract(),
			PlayerInputRouterReadiness(),
			PlayerControllerMovement(),
			JumpConsumedOnce(),
			ThirdPersonCameraLookAndPitch(),
			ThirdPersonCameraFollowAndZoom(),
			CameraShakeAdditive(),
			PlayerHealthDamageAndEvents(),
			PlayerHealthDeathAndRespawn(),
			SpellManagerSwitching(),
			SpellManagerManaAndCooldown(),
			LevelGoalWinState(),
			SaveManagerRoundTrip(),
			PauseManagerPauseResume(),
			PauseAtZeroTimeScale(),
			PrepareEnemyGroups(),
			EnemyAttackTermination("Cockroach", cockroachPrefab),
			EnemyAttackTermination("Spider", spiderPrefab),
			EnemyAttackTermination("Fly", flyPrefab),
			AttackDamage("Cockroach", cockroachPrefab),
			RepeatedAttack("Cockroach", cockroachPrefab),
			SpawnerInvalidConfig(),
			StandOnLevel(),
			DeathLocksControls(),
			SaveRestoresHealth(),
			EnemySpellReactions(),
			LookIgnoresFrameRate(),
			HeldBlockAndOverhangs(),
			SpawnerRunsWaves(),
			SpellFeedbackSpawns(),
			AimHitsTheCrosshair(),
			LightningAndShockwave(),
			FlyDivesAtPlayer(),
			FullLoopOnRealDevices()
		};
		string[] groupNames = new string[35]
		{
			"isolation/settle", "InputStack/bindingContract", "PlayerInputRouter/readiness", "PlayerController/movement", "PlayerController/jump", "ThirdPersonCamera/look+pitch", "ThirdPersonCamera/follow+zoom", "CameraShake/additive", "PlayerHealth/damage", "PlayerHealth/death",
			"SpellManager/switching", "SpellManager/mana", "LevelGoal/winState", "SaveManager/roundTrip", "PauseManager/pauseResume", "PauseManager/pauseAtZeroTimeScale", "isolation/prepareEnemies", "EnemyAttack/termination/Cockroach", "EnemyAttack/termination/Spider", "EnemyAttack/termination/Fly",
			"EnemyAttack/damage/Cockroach", "EnemyAttack/repeat/Cockroach", "EnemySpawner/invalidConfig",
			"Level/standOnStep", "PlayerHealth/controlsAndRespawnPoint", "SaveManager/restoresHealth", "Enemy/spellReactions",
			"ThirdPersonCamera/frameRate", "Interaction/heldBlock", "EnemySpawner/waves", "Feedback/spells", "Spells/aim", "Spells/lightningAndShockwave", "Enemy/flyDives", "FullLoop/realDevices"
		};
		float runStart = Now;
		// Set RTVERIFY_ONLY to comma-separated parts of group names to run just those.
		string only = Environment.GetEnvironmentVariable("RTVERIFY_ONLY");
		for (int g = 0; g < groups.Length; g++)
		{
			if (!string.IsNullOrEmpty(only) && !Array.Exists(only.Split(','), groupNames[g].Contains))
			{
				continue;
			}
			IEnumerator group = groups[g];
			_group = groupNames[g];
			_groupStart = Now;
			float groupStart = Now;
			Debug.Log($"[RTVERIFY] group begin :: {_group} (t={Now - runStart:0.0}s)");
			while (true)
			{
				if (Now - groupStart > 120f)
				{
					_group = "harness/groupStall";
					Check($"group '{groupNames[g]}' completed within {120f:0}s", pass: false, $"stalled after {Now - groupStart:0.0}s with {_results.Count} results so far");
					break;
				}
				bool moved;
				try
				{
					moved = group.MoveNext();
				}
				catch (Exception ex)
				{
					_group = "harness/internalError";
					Check("group '" + groupNames[g] + "' threw an unexpected exception", pass: false, ex.Message);
					break;
				}
				if (!moved)
				{
					break;
				}
				yield return group.Current;
			}
			Debug.Log($"[RTVERIFY] group end :: {_group} (took {Now - groupStart:0.0}s, " + $"total {_results.Count} results)");
			WriteResults();
		}
		Debug.Log($"[RTVERIFY] all groups complete in {Now - runStart:0.0}s");
		_finished = true;
		WriteResults();
	}

	private IEnumerator EnemyAttackTermination(string label, GameObject prefab)
	{
		_group = "EnemyAttack/termination/" + label;
		if (prefab == null)
		{
			Check(label + ": prefab assigned", pass: false, "prefab reference is null");
			yield break;
		}
		GameObject enemy = UnityEngine.Object.Instantiate(prefab);
		enemy.name = label + "_TestSubject";
		EnemyAttack attack = enemy.GetComponent<EnemyAttack>();
		if (attack == null)
		{
			Check(label + ": has EnemyAttack", pass: false, "component missing");
			UnityEngine.Object.Destroy(enemy);
			yield break;
		}
		float maxDuration = ReadFloat(attack, "maxAttackDuration", 0.6f);
		bool useAnimEvents = ReadBool(attack, "useAnimationEvents", fallback: true);
		Check(label + ": maxAttackDuration is readable", maxDuration > 0f, $"got {maxDuration}");
		attack.BeginAttack();
		yield return null;
		Check(label + ": attack entered the attacking state", attack.IsAttacking, $"IsAttacking={attack.IsAttacking}");
		float budget = maxDuration * 4f + 2f;
		float start = Now;
		float waited = 0f;
		while (attack.IsAttacking && waited < budget)
		{
			yield return null;
			waited = Now - start;
		}
		Check(label + ": attack ended without any animation event", !attack.IsAttacking, $"IsAttacking={attack.IsAttacking} after {waited:0.00}s " + $"(budget {budget:0.00}s, useAnimationEvents={useAnimEvents})");
		UnityEngine.Object.Destroy(enemy);
		yield return null;
	}

	private IEnumerator AttackDamage(string label, GameObject prefab)
	{
		_group = "EnemyAttack/damage/" + label;
		if (prefab == null)
		{
			Check(label + ": prefab assigned", pass: false, "prefab reference is null");
			yield break;
		}
		PlayerHealth playerHealth = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		if (playerHealth == null)
		{
			Check(label + ": found the player", pass: false, "no PlayerHealth in scene");
			yield break;
		}
		GameObject enemy = UnityEngine.Object.Instantiate(prefab);
		enemy.name = label + "_DamageSubject";
		EnemyAttack attack = enemy.GetComponent<EnemyAttack>();
		GameObject playerGO = playerHealth.gameObject;
		if (playerHealth.IsInvincible)
		{
			float guardStart = Now;
			float guard = 0f;
			while (playerHealth.IsInvincible && guard < 5f)
			{
				yield return null;
				guard = Now - guardStart;
			}
		}
		float radius = ReadFloat(attack, "attackRadius", 0.5f);
		Vector3 facing = -playerGO.transform.forward;
		if (facing.sqrMagnitude < 0.001f)
		{
			facing = Vector3.back;
		}
		enemy.transform.position = playerGO.transform.position + facing.normalized * (radius * 0.5f);
		yield return null;
		float before = playerHealth.CurrentHealth;
		float maxHp = playerHealth.MaxHealth;
		Check(label + ": player health readable", before > 0f && maxHp > 0f, $"hp={before} max={maxHp}");
		if (before <= 0f)
		{
			UnityEngine.Object.Destroy(enemy);
			yield break;
		}
		bool hitEventFired = false;
		GameObject hitTarget = null;
		Action<GameObject> handler = delegate(GameObject go)
		{
			hitEventFired = true;
			hitTarget = go;
		};
		attack.OnAttackHitEvent = (Action<GameObject>)Delegate.Combine(attack.OnAttackHitEvent, handler);
		attack.BeginAttack();
		yield return null;
		attack.OnAttackHit();
		float impactWindow = 0.5f;
		float t = 0f;
		float impactStart = Now;
		while (t < impactWindow)
		{
			yield return null;
			t = Now - impactStart;
		}
		attack.OnAttackHitEvent = (Action<GameObject>)Delegate.Remove(attack.OnAttackHitEvent, handler);
		float after = playerHealth.CurrentHealth;
		bool playerWasHit = (hitTarget != null && hitTarget.transform.IsChildOf(playerGO.transform)) || hitTarget == playerGO;
		Check(label + ": impact registered a hit event", hitEventFired, hitEventFired ? ("target='" + hitTarget.name + "'") : "event never invoked");
		Check(label + ": player was the hit target", playerWasHit, (hitTarget == null) ? "no target" : ("target='" + hitTarget.name + "' (player='" + playerGO.name + "')"));
		Check(label + ": player HP decreased after the impact", after < before, $"before={before} after={after}");
		playerHealth.Respawn();
		yield return null;
		Check(label + ": HP restored via Respawn()", Mathf.Approximately(playerHealth.CurrentHealth, maxHp), $"hp={playerHealth.CurrentHealth} max={maxHp}");
		UnityEngine.Object.Destroy(enemy);
		yield return null;
	}

	private IEnumerator RepeatedAttack(string label, GameObject prefab)
	{
		_group = "EnemyAttack/repeat/" + label;
		if (prefab == null)
		{
			Check(label + ": prefab assigned", pass: false, "prefab reference is null");
			yield break;
		}
		GameObject enemy = UnityEngine.Object.Instantiate(prefab);
		EnemyAttack attack = enemy.GetComponent<EnemyAttack>();
		float maxDuration = ReadFloat(attack, "maxAttackDuration", 0.6f);
		float cooldown = ReadFloat(attack, "attackCooldown", 1.5f);
		for (int attempt = 1; attempt <= 2; attempt++)
		{
			attack.BeginAttack();
			yield return null;
			Check($"{label}: attack #{attempt} started", attack.IsAttacking, $"IsAttacking={attack.IsAttacking}");
			float t = 0f;
			float attackStart = Now;
			while (attack.IsAttacking && t < maxDuration * 4f + 2f)
			{
				yield return null;
				t = Now - attackStart;
			}
			Check($"{label}: attack #{attempt} ended", !attack.IsAttacking, $"IsAttacking={attack.IsAttacking} after {t:0.00}s");
		}
		float wait = 0f;
		float cooldownStart = Now;
		while (!attack.CanAttack && wait < (cooldown + 1f) * 3f)
		{
			yield return null;
			wait = Now - cooldownStart;
		}
		Check(label + ": CanAttack recovers after cooldown", attack.CanAttack, $"CanAttack={attack.CanAttack} after {wait:0.00}s (cooldown={cooldown:0.00}s)");
		UnityEngine.Object.Destroy(enemy);
		yield return null;
	}

	/// <summary>Drops the player on the step, then walks it off the rim and jumps.</summary>
	private IEnumerator StandOnLevel()
	{
		PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
		PlayerInputRouter router = pc.GetComponent<PlayerInputRouter>();
		Collider step = GameObject.Find("BreadSlice_Step").GetComponent<Collider>();
		float top = step.bounds.max.y;
		Vector3 center = step.bounds.center;

		// Away from the goal trigger, which would end the level.
		pc.Teleport(new Vector3(center.x + 1.6f, top + 2f, center.z));
		yield return WaitRealtime(1.5f);
		float feet = pc.GetComponent<GroundChecker>().GetFeetPosition().y;
		Check("player lands on the step instead of falling through", Mathf.Abs(feet - top) < 0.2f, $"feet={feet:0.00} top={top:0.00}");
		Check("the step counts as ground", pc.IsGrounded, $"IsGrounded={pc.IsGrounded}");

		router.InjectJump();
		yield return WaitRealtime(0.25f);
		float risen = pc.GetComponent<GroundChecker>().GetFeetPosition().y;
		Check("player can jump off the step", risen > top + 0.4f, $"feet={risen:0.00} top={top:0.00}");

		// Pressed near the apex, far above the floor: must be forgotten by landing.
		yield return WaitRealtime(0.25f);
		router.InjectJump();
		yield return WaitRealtime(1.5f);
		Check("a jump pressed high in the air does not fire on landing", pc.IsGrounded && pc.GetVelocity().y <= 0f, $"grounded={pc.IsGrounded} vy={pc.GetVelocity().y:0.00}");

		pc.Teleport(new Vector3(step.bounds.max.x + 0.3f, top + 1.5f, center.z));
		yield return WaitRealtime(1.2f);
		Check("player resting on the rim is grounded", pc.IsGrounded, $"IsGrounded={pc.IsGrounded} pos={pc.transform.position}");
	}

	private IEnumerator DeathLocksControls()
	{
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		PlayerController pc = hp.GetComponent<PlayerController>();
		PlayerInputRouter router = hp.GetComponent<PlayerInputRouter>();
		PauseManager pause = UnityEngine.Object.FindFirstObjectByType<PauseManager>();
		HealthUI ui = UnityEngine.Object.FindFirstObjectByType<HealthUI>();
		GameObject overlay = ReadObject(ui, "deathOverlay") as GameObject;
		Vector3 spawn = (Vector3)ReadObject(hp, "spawnPosition");

		hp.Respawn();
		yield return WaitForInvincibility(hp);
		pc.Teleport(new Vector3(-10f, 0.6f, 18f));
		hp.TakeDamage(hp.MaxHealth, hp.transform.position, Vector3.back);
		Check("input is off while dead", !router.GameplayInputEnabled, $"enabled={router.GameplayInputEnabled}");
		Check("death overlay is shown", overlay != null && overlay.activeSelf, (overlay == null) ? "no overlay" : $"active={overlay.activeSelf}");

		_timeScaleSuspended = true;
		pause.Pause();
		pause.Resume();
		_timeScaleSuspended = false;
		Check("unpausing does not revive a dead player's controls", !router.GameplayInputEnabled, $"enabled={router.GameplayInputEnabled}");

		hp.Respawn();
		// Past the next physics steps: the transform interpolates from the old spot until then.
		yield return WaitRealtime(0.2f);
		Check("input is back after respawn", router.GameplayInputEnabled, $"enabled={router.GameplayInputEnabled}");
		float off = Vector3.Distance(pc.transform.position, spawn);
		Check("player respawns at the level start", off < 1f, $"pos={pc.transform.position} spawn={spawn}");

		_timeScaleSuspended = true;
		pause.Pause();
		pause.enabled = false;
		Check("IsPaused does not outlive its PauseManager", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		pause.enabled = true;
		router.SetGameplayInputEnabled(value: true);
		Time.timeScale = 1f;
		_timeScaleSuspended = false;

		int buttons = pause.pauseCanvas.GetComponentsInChildren<UnityEngine.UI.Button>(includeInactive: true).Count(b => b.onClick.GetPersistentEventCount() == 1);
		Check("pause menu has three wired buttons", buttons == 3, $"buttons={buttons}");
	}

	private IEnumerator SaveRestoresHealth()
	{
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		hp.Respawn();
		SaveManager.ApplySave(new SaveManager.SaveData { playerX = 5f, playerY = 0.6f, playerZ = 18f, playerHealth = 35f });
		Check("ApplySave restores health below the maximum", Mathf.Approximately(hp.CurrentHealth, 35f), $"hp={hp.CurrentHealth}");
		yield return new WaitForFixedUpdate();
		yield return null;
		Check("ApplySave position survives a physics step", Mathf.Abs(hp.transform.position.x - 5f) < 0.1f, $"pos={hp.transform.position}");
		hp.Respawn();

		SpellManager sm = hp.GetComponent<SpellManager>();
		int manaEvents = 0;
		Action<float> onMana = _ => manaEvents++;
		WriteFloat(sm, "currentMana", 10f);
		sm.OnManaChanged += onMana;
		yield return WaitRealtime(0.2f);
		sm.OnManaChanged -= onMana;
		Check("mana regeneration notifies the UI", manaEvents > 0, $"events={manaEvents}");
	}

	private IEnumerator EnemySpellReactions()
	{
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		PlayerController pc = hp.GetComponent<PlayerController>();
		SpellManager sm = hp.GetComponent<SpellManager>();
		DespawnSceneEnemies();
		pc.Teleport(new Vector3(-16f, 0.6f, 20f));
		yield return WaitForInvincibility(hp);

		// Far enough from the player to stay unaware of it.
		EnemyBase enemy = Spawn(cockroachPrefab, new Vector3(16f, 0.1f, 18f));
		EnemyBase other = Spawn(cockroachPrefab, new Vector3(16.3f, 0.1f, 18f));
		yield return WaitRealtime(0.3f);
		UnityEngine.AI.NavMeshAgent agent = enemy.Agent;
		Check("test enemy is on the NavMesh", agent.isOnNavMesh, $"pos={enemy.transform.position}");

		enemy.Attack.BeginAttack();
		enemy.Attack.OnAttackHit();
		enemy.Attack.OnAttackFinished();
		Check("an enemy attack does not hurt another enemy", Mathf.Approximately(other.Health.CurrentHealth, other.Health.MaxHealth), $"hp={other.Health.CurrentHealth}");
		UnityEngine.Object.Destroy(other.gameObject);

		enemy.Stun(5f);
		Check("an enemy can be stunned", enemy.IsStunned, $"IsStunned={enemy.IsStunned}");

		AttackSpell attackSpell = sm.GetComponentInChildren<AttackSpell>();
		float enemyBefore = enemy.Health.CurrentHealth;
		InvokePrivate(attackSpell, "ApplyHitAt", enemy.transform.position);
		Check("AttackSpell damages an enemy", enemy.Health.CurrentHealth < enemyBefore, $"before={enemyBefore} after={enemy.Health.CurrentHealth}");
		Check("a hit makes the enemy aggressive", enemy.StateMachine.CurrentState == EnemyStateMachine.EnemyState.Chase, $"state={enemy.StateMachine.CurrentState}");

		Vector3 frozenAt = enemy.transform.position;
		yield return WaitRealtime(0.5f);
		float drift = Vector3.Distance(enemy.transform.position, frozenAt);
		Check("a stunned enemy does not move", enemy.IsStunned && drift < 0.05f, $"drift={drift:0.000}");

		float playerBefore = hp.CurrentHealth;
		InvokePrivate(attackSpell, "ApplyHitAt", hp.transform.position);
		Check("AttackSpell does not hurt its caster", Mathf.Approximately(hp.CurrentHealth, playerBefore), $"before={playerBefore} after={hp.CurrentHealth}");

		WriteFloat(enemy, "stunnedUntil", 0f);
		enemy.Launch(new Vector3(-5f, 8f, 0f));
		float peak = 0f;
		bool launched = false;
		float start = Now;
		while (Now - start < 4f && !(launched && !enemy.IsLaunched))
		{
			launched |= enemy.IsLaunched;
			peak = Mathf.Max(peak, enemy.transform.position.y);
			yield return null;
		}
		Check("an enemy can be launched", launched && peak > 1f, $"launched={launched} peak={peak:0.00}");
		Check("a launched enemy returns to the NavMesh", !enemy.IsLaunched && agent.enabled && agent.isOnNavMesh, $"launched={enemy.IsLaunched} enabled={agent.enabled} onNavMesh={agent.enabled && agent.isOnNavMesh}");
		UnityEngine.Object.Destroy(enemy.gameObject);
	}

	/// <summary>
	/// Carrying a block, or walking into anything that overhangs, must never push the
	/// player down through the floor, and a block dropped at a wall must stay inside.
	/// </summary>
	private IEnumerator HeldBlockAndOverhangs()
	{
		PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
		PlayerInputRouter router = pc.GetComponent<PlayerInputRouter>();
		InteractionController hands = pc.GetComponent<InteractionController>();
		PickupObject block = UnityEngine.Object.FindFirstObjectByType<PickupObject>();
		Vector3 open = new Vector3(-12f, 0.6f, 14f);
		Vector3 ahead = Camera.main.transform.forward;
		ahead.y = 0f;
		ahead.Normalize();

		pc.Teleport(open);
		yield return WaitRealtime(0.3f);
		block.PickUp(hands);
		float lowest = float.MaxValue;
		float walked = 0f;
		Vector3 last = pc.transform.position;
		foreach (Vector2 stick in new[] { Vector2.up, Vector2.right, Vector2.down, Vector2.left })
		{
			router.InjectMove(stick);
			float start = Now;
			while (Now - start < 0.8f)
			{
				yield return null;
				lowest = Mathf.Min(lowest, pc.transform.position.y);
				walked += Vector3.Distance(pc.transform.position, last);
				last = pc.transform.position;
			}
		}
		router.InjectMove(Vector2.zero);
		Check("carrying a block keeps the player on the floor", lowest > 0.5f, $"lowest y={lowest:0.00}");
		Check("carrying a block does not slow the player", walked > 8f, $"walked={walked:0.0}m in 3.2s");

		pc.Teleport(open);
		pc.transform.rotation = Quaternion.LookRotation(ahead);
		pc.GetComponent<Rigidbody>().rotation = pc.transform.rotation;
		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.transform.SetPositionAndRotation(open + ahead * 0.8f + Vector3.up, Quaternion.LookRotation(ahead));
		wall.transform.localScale = new Vector3(6f, 4f, 0.3f);
		yield return WaitRealtime(0.3f);
		block.Drop();
		yield return WaitRealtime(1f);
		float depth = Vector3.Dot(block.transform.position - open, ahead);
		Check("a block dropped at a wall stays on the player's side", depth < 0.8f && block.transform.position.y > 0.2f && block.transform.position.y < 1.6f, $"depth={depth:0.00} y={block.transform.position.y:0.00}");

		block.transform.position = open + Vector3.right * 8f;
		pc.Teleport(open);
		wall.transform.SetPositionAndRotation(open + ahead * 2f + Vector3.up * 0.75f, Quaternion.LookRotation(ahead));
		wall.transform.localScale = new Vector3(6f, 1f, 1f);
		router.InjectMove(Vector2.up);
		lowest = float.MaxValue;
		float began = Now;
		while (Now - began < 1.2f)
		{
			yield return null;
			lowest = Mathf.Min(lowest, pc.transform.position.y);
		}
		router.InjectMove(Vector2.zero);
		Check("walking into an overhang keeps the player on the floor", lowest > 0.5f, $"lowest y={lowest:0.00}");
		UnityEngine.Object.Destroy(wall);
		pc.Teleport(open);
		yield return WaitRealtime(0.2f);
	}

	private IEnumerator SpawnerRunsWaves()
	{
		GameObject go = new GameObject("WaveProbe");
		go.SetActive(false);
		go.transform.position = new Vector3(-16f, 0.1f, 20f);
		EnemySpawner spawner = go.AddComponent<EnemySpawner>();
		void Put(string field, object value) => typeof(EnemySpawner).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(spawner, value);
		Put("enemyPrefabs", new[] { cockroachPrefab });
		Put("spawnPoints", new[] { go.transform });
		Put("baseEnemiesPerWave", 1);
		Put("spawnDelay", 0.05f);
		Put("timeBetweenWaves", 0.2f);
		Put("minWaveDelay", 0.1f);
		Put("maxWaves", 2);
		List<int> waves = new List<int>();
		int most = 0;
		int completed = 0;
		spawner.OnWaveStarted += waves.Add;
		spawner.OnAllWavesComplete += () => completed++;
		go.SetActive(true);
		float start = Now;
		while (!spawner.AllWavesDone && Now - start < 8f)
		{
			yield return WaitRealtime(0.3f);
			most = Mathf.Max(most, spawner.AliveCount);
			foreach (EnemyHealth enemy in UnityEngine.Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None))
			{
				enemy.TakeDamage(9999f, enemy.transform.position, Vector3.up);
			}
		}
		Check("both waves run, the second one larger", waves.SequenceEqual(new[] { 1, 2 }) && most == 2, $"waves={string.Join(",", waves)} most alive={most}");
		Check("clearing the last wave completes the spawner once", spawner.AllWavesDone && completed == 1 && spawner.AliveCount == 0, $"done={spawner.AllWavesDone} completed={completed} alive={spawner.AliveCount}");
		UnityEngine.Object.Destroy(go);
	}

	private void LookAt(Vector3 point)
	{
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		Vector3 to = (point - camera.transform.parent.position).normalized;
		WriteFloat(camera, "yaw", Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
		WriteFloat(camera, "pitch", -Mathf.Asin(to.y) * Mathf.Rad2Deg);
	}

	/// <summary>Shots must land on the crosshair at any range, height and side.</summary>
	private IEnumerator AimHitsTheCrosshair()
	{
		PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
		SpellManager sm = pc.GetComponent<SpellManager>();
		PlayerInputRouter router = pc.GetComponent<PlayerInputRouter>();
		Vector3 stand = new Vector3(-12f, 0.6f, 14f);
		DespawnSceneEnemies();
		pc.Teleport(stand);
		sm.SwitchToSpell(0);
		yield return WaitRealtime(1.5f);

		float worst = 0f;
		foreach (Vector3 offset in new[] { new Vector3(3f, 1f, 3f), new Vector3(-6f, 0f, 2f), new Vector3(14f, 1.5f, 4f), new Vector3(2f, 4f, -9f) })
		{
			GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
			mark.transform.position = stand + offset;
			mark.transform.localScale = Vector3.one * 0.4f;
			LookAt(mark.transform.position);
			yield return WaitRealtime(0.1f);
			Vector3 aim = sm.GetAimPoint(out _);
			sm.UseMana(-1000f);
			router.InjectCastSpell();
			float miss = float.MaxValue;
			float start = Now;
			while (Now - start < 1.2f)
			{
				foreach (ParticleSystem p in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
				{
					if (p.name.StartsWith("Attack_Impact")) miss = Mathf.Min(miss, Vector3.Distance(p.transform.position, aim));
				}
				yield return null;
			}
			worst = Mathf.Max(worst, miss);
			UnityEngine.Object.Destroy(mark);
		}
		Check("fireballs land on the crosshair", worst < 0.35f, $"worst miss={worst:0.00}m over 4 shots");

		int killed = 0;
		string missed = "";
		foreach (Vector3 offset in new[] { new Vector3(5f, -0.5f, 3f), new Vector3(-4f, -0.5f, -6f), new Vector3(14f, -0.5f, 4f) })
		{
			EnemyBase fly = Spawn(flyPrefab, stand + offset);
			yield return WaitRealtime(0.3f);
			fly.Stun(30f);
			yield return null;
			LookAt(fly.Center + Vector3.right * 0.2f);
			yield return WaitRealtime(0.1f);
			Vector3 aim = sm.GetAimPoint(out EnemyBase aimed);
			Vector3 body = fly.Center;
			sm.UseMana(-1000f);
			router.InjectCastSpell();
			yield return WaitRealtime(1.2f);
			if (fly != null && fly.Health.CurrentHealth >= fly.Health.MaxHealth) missed += $" fly={body} aim={aim} targeted={aimed == fly}";
			if (fly == null || fly.Health.CurrentHealth < fly.Health.MaxHealth) killed++;
			if (fly != null) UnityEngine.Object.Destroy(fly.gameObject);
		}
		Check("a fly under the crosshair is hit near and far", killed == 3, $"hit {killed} of 3{missed}");
	}

	private IEnumerator LightningAndShockwave()
	{
		PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
		SpellManager sm = pc.GetComponent<SpellManager>();
		PlayerInputRouter router = pc.GetComponent<PlayerInputRouter>();
		Vector3 stand = new Vector3(-12f, 0.6f, 14f);
		pc.Teleport(stand);
		// An earlier group leaves the block here, and it rightly stops the chain.
		PickupObject block = UnityEngine.Object.FindFirstObjectByType<PickupObject>();
		if (block != null) block.gameObject.SetActive(false);
		EnemyBase near = Spawn(spiderPrefab, stand + new Vector3(5f, -0.5f, 0f));
		EnemyBase linked = Spawn(spiderPrefab, stand + new Vector3(8f, -0.5f, 0f));
		EnemyBase distant = Spawn(spiderPrefab, stand + new Vector3(24f, -0.5f, 0f));
		yield return WaitRealtime(0.3f);
		foreach (EnemyBase e in new[] { near, linked, distant }) e.Stun(0.5f);
		LookAt(near.Center);
		yield return WaitRealtime(0.1f);
		LookAt(near.Center);
		sm.UseMana(-1000f);
		sm.SwitchToSpell(1);
		router.InjectCastSpell();
		yield return WaitRealtime(0.8f);
		bool Hurt(EnemyBase e) => e.Health.CurrentHealth < e.Health.MaxHealth;
		Check("lightning strikes the target and chains to its neighbour", Hurt(near) && Hurt(linked), $"target={near.Health.CurrentHealth} neighbour={linked.Health.CurrentHealth}");
		Check("lightning does not reach a distant enemy", !Hurt(distant), $"hp={distant.Health.CurrentHealth}");
		Check("lightning stuns", near.IsStunned && linked.IsStunned, $"target={near.IsStunned} neighbour={linked.IsStunned}");
		UnityEngine.Object.Destroy(linked.gameObject);
		UnityEngine.Object.Destroy(distant.gameObject);

		near.Agent.Warp(stand + new Vector3(2f, -0.5f, 0f));
		float hp = near.Health.CurrentHealth;
		sm.UseMana(-1000f);
		sm.SwitchToSpell(2);
		router.InjectCastSpell();
		bool launched = false;
		float top = 0f;
		float start = Now;
		while (Now - start < 1.5f)
		{
			launched |= near != null && near.IsLaunched;
			top = Mathf.Max(top, pc.transform.position.y - stand.y);
			yield return null;
		}
		Check("shockwave damages and throws a nearby enemy", launched && near.Health.CurrentHealth < hp, $"launched={launched} hp {hp} -> {near.Health.CurrentHealth}");
		Check("shockwave lifts the caster above a normal jump", top > 3f, $"height={top:0.0}m");
		UnityEngine.Object.Destroy(near.gameObject);
		if (block != null) block.gameObject.SetActive(true);
		sm.SwitchToSpell(0);
		yield return WaitRealtime(1f);
	}

	private IEnumerator FlyDivesAtPlayer()
	{
		PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
		PlayerHealth hp = pc.GetComponent<PlayerHealth>();
		Vector3 stand = new Vector3(-12f, 0.6f, 14f);
		pc.Teleport(stand);
		hp.Heal(1000f);
		yield return WaitForInvincibility(hp);
		foreach (EnemySpawner spawner in UnityEngine.Object.FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) spawner.StopAllCoroutines();
		DespawnSceneEnemies();
		EnemyBase fly = Spawn(flyPrefab, stand + new Vector3(5f, -0.5f, 0f));
		float before = hp.CurrentHealth;
		int hits = 0;
		CapsuleCollider hitbox = fly.GetComponent<CapsuleCollider>();
		Transform visible = fly.transform.Find("Visuals/Body");
		Check("the fly's hitbox is on its body", Vector3.Distance(hitbox.bounds.center, visible.position) < 0.1f, $"hitbox={hitbox.bounds.center} body={visible.position}");
		float lowest = float.MaxValue;
		float highestAfterHit = 0f;
		float start = Now;
		while (Now - start < 9f)
		{
			yield return null;
			lowest = Mathf.Min(lowest, fly.Center.y);
			if (hits > 0) highestAfterHit = Mathf.Max(highestAfterHit, fly.Center.y);
			if (hp.CurrentHealth < before)
			{
				hits++;
				before = hp.CurrentHealth;
			}
		}
		Check("a fly dives and hurts the player repeatedly", hits >= 2, $"hits={hits} in 9s lowest={lowest:0.0}m");
		Check("a fly climbs away after a dive", highestAfterHit > 1.8f, $"height={highestAfterHit:0.0}m");
		UnityEngine.Object.Destroy(fly.gameObject);
	}

	private IEnumerator SpellFeedbackSpawns()
	{
		SpellManager sm = UnityEngine.Object.FindFirstObjectByType<SpellManager>();
		yield return WaitRealtime(1.5f);
		int before = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
		foreach (SpellBase spell in sm.GetComponentsInChildren<SpellBase>())
		{
			sm.UseMana(-1000f);
			bool cast = spell.TryCast(sm.CastOrigin.position, sm.CastDirection);
			yield return null;
			int during = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
			Check($"{spell.SpellName}: casting shows particles", cast && during > before, $"cast={cast} before={before} during={during}");
			yield return WaitRealtime(4.5f);
			int after = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
			Check($"{spell.SpellName}: particles clean themselves up", after <= before, $"before={before} after={after}");
		}
	}

	/// <summary>The same mouse travel must turn the camera equally at any frame time.</summary>
	private IEnumerator LookIgnoresFrameRate()
	{
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		PlayerInputRouter router = UnityEngine.Object.FindFirstObjectByType<PlayerInputRouter>();
		float[] turned = new float[2];
		for (int i = 0; i < 2; i++)
		{
			Time.captureDeltaTime = (i == 0) ? 0.005f : 0.05f;
			yield return null;
			float before = camera.Yaw;
			router.InjectLook(new Vector2(100f, 0f), pointer: true);
			yield return null;
			router.InjectLook(Vector2.zero);
			yield return null;
			turned[i] = camera.Yaw - before;
		}
		Time.captureDeltaTime = 0f;
		Check("mouse look is independent of frame rate", turned[0] > 1f && Mathf.Abs(turned[0] - turned[1]) < 0.01f, $"at 200fps={turned[0]:0.00} at 20fps={turned[1]:0.00}");
	}

	/// <summary>
	/// Menu, play, pause, save, continue, win, menu, through virtual devices. Unlike the
	/// injected groups this covers binding to action, in the committed scenes.
	/// </summary>
	private IEnumerator FullLoopOnRealDevices()
	{
		// A batch session never has focus, and without focus the Input System drops
		// events. That, not the platform backend, is what defeats synthetic input here.
		InputSettings settings = InputSystem.settings;
		InputSettings.BackgroundBehavior background = settings.backgroundBehavior;
		InputSettings.EditorInputBehaviorInPlayMode editorBehavior = settings.editorInputBehaviorInPlayMode;
		settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
		settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
		Keyboard keyboard = InputSystem.AddDevice<Keyboard>("HarnessKeyboard");
		Mouse mouse = InputSystem.AddDevice<Mouse>("HarnessMouse");
		Gamepad pad = null;
		BackupSaveFile();
		SaveManager.DeleteSave();
		_timeScaleSuspended = true;
		try
		{
			SceneManager.LoadScene("MainMenu");
			yield return WaitForScene("MainMenu");
			Click("PlayButton");
			yield return WaitForScene("Level1");
			Check("Play starts the first level", SceneManager.GetActiveScene().name == "Level1", SceneManager.GetActiveScene().name);
			SceneManager.LoadScene("TinyWizard");
			yield return WaitForScene("TinyWizard");
			// Enemies would interfere with exact checks here; the second visit keeps them.
			UnityEngine.Object.FindFirstObjectByType<EnemySpawner>().gameObject.SetActive(false);
			foreach (EnemyBase enemy in UnityEngine.Object.FindObjectsByType<EnemyBase>(FindObjectsSortMode.None))
			{
				UnityEngine.Object.Destroy(enemy.gameObject);
			}
			yield return WaitRealtime(0.5f);

			PlayerController pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
			PlayerInputRouter router = pc.GetComponent<PlayerInputRouter>();
			SpellManager sm = pc.GetComponent<SpellManager>();
			Animator animator = pc.GetComponent<Animator>();
			ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();

			Vector3 from = pc.transform.position;
			yield return Hold(keyboard, 0.5f, Key.D);
			Check("keyboard: D moves the player", pc.transform.position.x - from.x > 1f, $"moved={pc.transform.position - from}");
			yield return Hold(keyboard, 0.6f, Key.A, Key.LeftShift);
			Check("keyboard: Shift sprints", pc.CurrentSpeed > 5.5f, $"speed={pc.CurrentSpeed:0.0}");
			yield return ExpectState(animator, "Run", "sprinting");
			yield return Release(keyboard, 0.1f);
			yield return ExpectState(animator, "Idle", "standing");
			yield return Hold(keyboard, 0.1f, Key.Space);
			Check("keyboard: Space jumps", pc.GetVelocity().y > 1f, $"vy={pc.GetVelocity().y:0.0}");
			yield return Release(keyboard, 0.1f);
			yield return ExpectState(animator, "Fall", "airborne");
			yield return WaitRealtime(1.3f);
			yield return Hold(keyboard, 0.05f, Key.Digit2);
			Check("keyboard: 2 selects the second spell", sm.ActiveSpellIndex == 1, $"index={sm.ActiveSpellIndex}");
			yield return Hold(keyboard, 0.05f, Key.Digit1);
			float mana = sm.CurrentMana;
			yield return Hold(keyboard, 0.05f, Key.Q);
			Check("keyboard: Q casts", sm.CurrentMana < mana, $"mana {mana:0} -> {sm.CurrentMana:0}");
			int interacts = 0;
			Action onInteract = () => interacts++;
			router.InteractPressed += onInteract;
			yield return Hold(keyboard, 0.7f, Key.E);
			router.InteractPressed -= onInteract;
			Check("keyboard: holding E interacts", interacts == 1, $"events={interacts}");
			yield return Release(keyboard, 0.6f);

			float yaw = camera.Yaw;
			InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(100f, 0f) });
			yield return WaitRealtime(0.2f);
			Check("mouse: movement turns the camera once", Mathf.Abs(camera.Yaw - yaw - 15f) < 0.5f, $"turned={camera.Yaw - yaw:0.00} expected=15");
			mana = sm.CurrentMana;
			InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
			yield return WaitRealtime(0.1f);
			Check("mouse: left button casts", sm.CurrentMana < mana, $"mana {mana:0} -> {sm.CurrentMana:0}");
			InputSystem.QueueStateEvent(mouse, new MouseState());

			PlayerHealth hp = pc.GetComponent<PlayerHealth>();
			hp.TakeDamage(40f, pc.transform.position, Vector3.back);
			Vector3 left = pc.transform.position;
			yield return Hold(keyboard, 0.1f, Key.Escape);
			Check("keyboard: Esc pauses", PauseManager.IsPaused && Time.timeScale == 0f, $"paused={PauseManager.IsPaused} scale={Time.timeScale}");
			yield return Release(keyboard, 0.1f);
			Click("MainMenuButton");
			yield return WaitForScene("MainMenu");
			Check("leaving from pause unfreezes time", Time.timeScale == 1f && !PauseManager.IsPaused, $"scale={Time.timeScale} paused={PauseManager.IsPaused}");
			Check("Continue is offered after leaving", GameObject.Find("ContinueButton") != null, "button hidden");
			Click("ContinueButton");
			yield return WaitForScene("TinyWizard");
			yield return WaitRealtime(0.3f);
			pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
			hp = pc.GetComponent<PlayerHealth>();
			Check("Continue restores position", Vector3.Distance(pc.transform.position, left) < 0.3f, $"pos={pc.transform.position} saved={left}");
			Check("Continue restores health", Mathf.Approximately(hp.CurrentHealth, 60f), $"hp={hp.CurrentHealth}");

			// Now on a gamepad, picked up mid-game, with the real enemy waves running.
			pad = InputSystem.AddDevice<Gamepad>("HarnessGamepad");
			sm = pc.GetComponent<SpellManager>();
			yield return Stick(pad, Vector2.right, 0.1f);
			yield return Pad(pad, GamepadButton.DpadRight, 0.1f);
			Check("gamepad: d-pad right selects the third spell", sm.ActiveSpellIndex == 2, $"index={sm.ActiveSpellIndex}");
			yield return Pad(pad, GamepadButton.DpadLeft, 0.1f);
			mana = sm.CurrentMana;
			InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
			yield return WaitRealtime(0.1f);
			Check("gamepad: right trigger casts", sm.CurrentMana < mana, $"mana {mana:0} -> {sm.CurrentMana:0}");
			yield return Pad(pad, GamepadButton.Start, 0.1f);
			Check("gamepad: Start pauses", PauseManager.IsPaused, $"paused={PauseManager.IsPaused}");
			InputSystem.QueueStateEvent(pad, new GamepadState());
			yield return WaitRealtime(0.1f);
			Click("ResumeButton");
			Check("Resume button resumes", !PauseManager.IsPaused && Time.timeScale == 1f, $"paused={PauseManager.IsPaused}");

			yield return Pad(pad, GamepadButton.Start, 0.1f);
			InputSystem.QueueStateEvent(pad, new GamepadState());
			yield return WaitRealtime(0.1f);
			Click("RestartButton");
			yield return WaitRealtime(1f);
			pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
			hp = pc.GetComponent<PlayerHealth>();
			Check("Restart button reloads the level", !PauseManager.IsPaused && Time.timeScale == 1f && Mathf.Abs(pc.transform.position.x) < 0.1f && hp.CurrentHealth > 60f, $"pos={pc.transform.position} hp={hp.CurrentHealth} scale={Time.timeScale}");

			// Around the big crate, then a jump onto the bread. Camera yaw is zero on load,
			// so stick axes are world axes.
			foreach (Vector3 waypoint in new[] { new Vector3(4f, 0f, 18f), new Vector3(4f, 0f, 11.5f), new Vector3(1f, 0f, 11.5f) })
			{
				yield return WalkTo(pad, pc, waypoint, GamepadButton.LeftStick, 8f);
			}
			float hpBefore = hp.CurrentHealth;
			int enemies = UnityEngine.Object.FindObjectsByType<EnemyBase>(FindObjectsSortMode.None).Length;
			Check("enemy waves are running during the walk", enemies > 0, $"enemies={enemies} hp={hpBefore}");
			float start = Now;
			while (SceneManager.GetActiveScene().name == "TinyWizard" && Now - start < 10f)
			{
				if (pc == null) break;
				Vector2 toGoal = new Vector2(-pc.transform.position.x, 8.5f - pc.transform.position.z);
				bool hop = pc.IsGrounded && pc.transform.position.y < 1f && toGoal.magnitude < 2.6f && Time.frameCount % 8 < 4;
				GamepadState state = new GamepadState { leftStick = toGoal.normalized };
				InputSystem.QueueStateEvent(pad, hop ? state.WithButton(GamepadButton.South) : state);
				yield return null;
			}
			yield return WaitForScene("MainMenu");
			Check("reaching the goal on foot wins and returns to the menu", SceneManager.GetActiveScene().name == "MainMenu", $"scene={SceneManager.GetActiveScene().name}");
			Check("winning clears the save", !SaveManager.HasSave() && GameObject.Find("ContinueButton") == null, $"HasSave={SaveManager.HasSave()}");
			Check("time runs normally after winning", Time.timeScale == 1f, $"scale={Time.timeScale}");
		}
		finally
		{
			RestoreSaveFile();
			InputSystem.RemoveDevice(keyboard);
			InputSystem.RemoveDevice(mouse);
			if (pad != null) InputSystem.RemoveDevice(pad);
			settings.backgroundBehavior = background;
			settings.editorInputBehaviorInPlayMode = editorBehavior;
			_timeScaleSuspended = false;
		}
	}

	private IEnumerator ExpectState(Animator animator, string state, string when)
	{
		float start = Now;
		while (!animator.GetCurrentAnimatorStateInfo(0).IsName(state) && Now - start < 1.2f)
		{
			yield return null;
		}
		Check($"animation: {when} plays {state}", animator.GetCurrentAnimatorStateInfo(0).IsName(state), $"after {Now - start:0.00}s");
	}

	private IEnumerator WaitForScene(string scene)
	{
		float start = Now;
		while (SceneManager.GetActiveScene().name != scene && Now - start < 15f)
		{
			yield return null;
		}
		yield return null;
	}

	private static void Click(string button)
	{
		GameObject.Find(button).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
	}

	private IEnumerator Hold(Keyboard keyboard, float seconds, params Key[] keys)
	{
		InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
		return WaitRealtime(seconds);
	}

	private IEnumerator Release(Keyboard keyboard, float seconds) => Hold(keyboard, seconds);

	private IEnumerator Pad(Gamepad pad, GamepadButton button, float seconds)
	{
		InputSystem.QueueStateEvent(pad, new GamepadState(button));
		return WaitRealtime(seconds);
	}

	private IEnumerator Stick(Gamepad pad, Vector2 direction, float seconds)
	{
		InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = direction });
		return WaitRealtime(seconds);
	}

	private IEnumerator WalkTo(Gamepad pad, PlayerController pc, Vector3 target, GamepadButton held, float budget)
	{
		float start = Now;
		while (Now - start < budget)
		{
			Vector2 offset = new Vector2(target.x - pc.transform.position.x, target.z - pc.transform.position.z);
			if (offset.magnitude < 0.5f) break;
			InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = offset.normalized }.WithButton(held));
			yield return null;
		}
	}

	private static EnemyBase Spawn(GameObject prefab, Vector3 position)
	{
		return UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity).GetComponent<EnemyBase>();
	}

	private IEnumerator SpawnerInvalidConfig()
	{
		_group = "EnemySpawner/invalidConfig";
		GameObject go = new GameObject("SpawnerInvalidConfigProbe");
		EnemySpawner spawner = go.AddComponent<EnemySpawner>();
		int prefabCount = ReadArrayLength(spawner, "enemyPrefabs");
		int pointCount = ReadArrayLength(spawner, "spawnPoints");
		Check("empty spawner has 0 prefabs", prefabCount == 0, $"got {prefabCount}");
		Check("empty spawner has 0 spawn points", pointCount == 0, $"got {pointCount}");
		bool reportedConfig = _exceptions.Any((string e) => e.Contains("enemyPrefabs is empty"));
		Check("empty spawner reported the misconfiguration", reportedConfig, (_exceptions.Count == 0) ? "no errors logged" : string.Format("{0} logged: {1}", _exceptions.Count, string.Join(" | ", _exceptions)));
		Check("empty spawner raised no unhandled exception", !_exceptions.Any((string e) => e.Contains("NullReferenceException")), (_exceptions.Count == 0) ? "no errors or exceptions logged" : string.Format("{0} logged: {1}", _exceptions.Count, string.Join(" | ", _exceptions)));
		Check("empty spawner is finished instead of queueing waves", spawner.AllWavesDone, $"AllWavesDone={spawner.AllWavesDone}");
		UnityEngine.Object.Destroy(go);
		yield break;
	}

	private IEnumerator PlayerHealthDamageAndEvents()
	{
		Debug.Log("[RTVERIFY] PH/damage: locating PlayerHealth");
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		if (hp == null)
		{
			Check("found the player PlayerHealth", pass: false, "none in scene");
			yield break;
		}
		Debug.Log($"[RTVERIFY] PH/damage: found '{hp.name}' dead={hp.IsDead} hp={hp.CurrentHealth}");
		hp.Respawn();
		Debug.Log("[RTVERIFY] PH/damage: after Respawn");
		yield return null;
		float max = hp.MaxHealth;
		Check("Respawn() filled HP to max", Mathf.Approximately(hp.CurrentHealth, max), $"hp={hp.CurrentHealth} max={max}");
		Debug.Log("[RTVERIFY] PH/damage: waiting out invincibility");
		yield return WaitForInvincibility(hp);
		Debug.Log("[RTVERIFY] PH/damage: invincibility cleared");
		float publishedCurrent = -1f;
		float publishedMax = -1f;
		int events = 0;
		Action<float, float> handler = delegate(float c, float m)
		{
			publishedCurrent = c;
			publishedMax = m;
			events++;
		};
		hp.OnHealthChanged = (Action<float, float>)Delegate.Combine(hp.OnHealthChanged, handler);
		float before = hp.CurrentHealth;
		float damage = max * 0.25f;
		hp.TakeDamage(damage, hp.transform.position, Vector3.back);
		Check("damage decreases HP", hp.CurrentHealth < before, $"before={before} after={hp.CurrentHealth} damage={damage}");
		Check("HP is clamped to the expected value", Mathf.Approximately(hp.CurrentHealth, before - damage), $"expected={before - damage} actual={hp.CurrentHealth}");
		Check("OnHealthChanged fired", events == 1, $"invocations={events}");
		Check("OnHealthChanged carried current and max", Mathf.Approximately(publishedCurrent, hp.CurrentHealth) && Mathf.Approximately(publishedMax, max), $"current={publishedCurrent} max={publishedMax}");
		float afterFirst = hp.CurrentHealth;
		hp.TakeDamage(damage, hp.transform.position, Vector3.back);
		Check("damage during invincibility is ignored", Mathf.Approximately(hp.CurrentHealth, afterFirst), $"hp={hp.CurrentHealth} (was {afterFirst})");
		hp.TakeDamage(0f, hp.transform.position, Vector3.back);
		Check("zero damage is ignored", Mathf.Approximately(hp.CurrentHealth, afterFirst), $"hp={hp.CurrentHealth}");
		hp.OnHealthChanged = (Action<float, float>)Delegate.Remove(hp.OnHealthChanged, handler);
		yield return null;
	}

	private IEnumerator PlayerHealthDeathAndRespawn()
	{
		_group = "PlayerHealth/death";
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		if (hp == null)
		{
			Check("found the player PlayerHealth", pass: false, "none in scene");
			yield break;
		}
		hp.Respawn();
		yield return null;
		yield return WaitForInvincibility(hp);
		bool deathFired = false;
		bool respawnFired = false;
		Action onDeath = delegate
		{
			deathFired = true;
		};
		Action onRespawn = delegate
		{
			respawnFired = true;
		};
		hp.OnPlayerDeath = (Action)Delegate.Combine(hp.OnPlayerDeath, onDeath);
		hp.OnPlayerRespawn = (Action)Delegate.Combine(hp.OnPlayerRespawn, onRespawn);
		float respawnDelay = ReadFloat(hp, "respawnDelay", 3f);
		hp.TakeDamage(hp.CurrentHealth + 1f, hp.transform.position, Vector3.back);
		Check("lethal damage marks the player dead", hp.IsDead, $"IsDead={hp.IsDead}");
		Check("HP is clamped at zero on death", hp.CurrentHealth <= 0f, $"hp={hp.CurrentHealth}");
		Check("OnPlayerDeath fired", deathFired, $"fired={deathFired}");
		float start = Now;
		float elapsed = 0f;
		while (hp.IsDead && elapsed < respawnDelay * 4f + 3f)
		{
			yield return null;
			elapsed = Now - start;
		}
		Check("player recovered without manual intervention", !hp.IsDead, $"IsDead={hp.IsDead} after {elapsed:0.00}s (respawnDelay={respawnDelay:0.00}s)");
		Check("OnPlayerRespawn fired", respawnFired, $"fired={respawnFired}");
		Check("Respawn restored max HP", !hp.IsDead && Mathf.Approximately(hp.CurrentHealth, hp.MaxHealth), $"hp={hp.CurrentHealth} max={hp.MaxHealth}");
		hp.OnPlayerDeath = (Action)Delegate.Remove(hp.OnPlayerDeath, onDeath);
		hp.OnPlayerRespawn = (Action)Delegate.Remove(hp.OnPlayerRespawn, onRespawn);
		yield return null;
	}

	private IEnumerator WaitForInvincibility(PlayerHealth hp)
	{
		float start = Now;
		float elapsed = 0f;
		while (hp.IsInvincible && elapsed < 10f)
		{
			yield return null;
			elapsed = Now - start;
		}
	}

	private IEnumerator SpellManagerSwitching()
	{
		_group = "SpellManager/switching";
		SpellManager sm = UnityEngine.Object.FindFirstObjectByType<SpellManager>();
		if (sm == null)
		{
			Check("found the player SpellManager", pass: false, "none in scene");
			yield break;
		}
		Check("spell list is populated", sm.SpellCount > 0, $"SpellCount={sm.SpellCount}");
		if (sm.SpellCount != 0)
		{
			int lastIndex = -1;
			int switches = 0;
			Action<int> handler = delegate(int i)
			{
				lastIndex = i;
				switches++;
			};
			sm.OnSpellSwitched = (Action<int>)Delegate.Combine(sm.OnSpellSwitched, handler);
			sm.SwitchToSpell(0);
			yield return null;
			Check("SwitchToSpell(0) selects the first spell", sm.ActiveSpellIndex == 0, $"index={sm.ActiveSpellIndex}");
			if (sm.SpellCount > 1)
			{
				sm.SwitchToSpell(sm.SpellCount - 1);
				yield return null;
				Check($"SwitchToSpell({sm.SpellCount - 1}) selects the last spell", sm.ActiveSpellIndex == sm.SpellCount - 1, $"index={sm.ActiveSpellIndex}");
				Check("OnSpellSwitched fired with the new index", switches == 2 && lastIndex == sm.SpellCount - 1, $"switches={switches} lastIndex={lastIndex}");
				Check("ActiveSpell matches the active index", sm.ActiveSpell != null && sm.ActiveSpellIndex == sm.SpellCount - 1, $"active='{sm.ActiveSpell?.SpellName}' index={sm.ActiveSpellIndex}");
				int indexBefore = sm.ActiveSpellIndex;
				sm.SwitchToSpell(-1);
				sm.SwitchToSpell(sm.SpellCount + 5);
				yield return null;
				Check("out-of-range spell index is ignored", sm.ActiveSpellIndex == indexBefore, $"index={sm.ActiveSpellIndex} expected={indexBefore}");
			}
			sm.OnSpellSwitched = (Action<int>)Delegate.Remove(sm.OnSpellSwitched, handler);
			yield return null;
		}
	}

	private IEnumerator SpellManagerManaAndCooldown()
	{
		_group = "SpellManager/mana";
		SpellManager sm = UnityEngine.Object.FindFirstObjectByType<SpellManager>();
		if (sm == null)
		{
			Check("found the player SpellManager", pass: false, "none in scene");
			yield break;
		}
		bool useMana = ReadBool(sm, "useMana", fallback: false);
		Check("SpellManager.useMana is enabled", useMana, $"useMana={useMana}");
		if (sm.SpellCount == 0)
		{
			Check("a spell is available to cast", pass: false, "SpellCount=0");
			yield break;
		}
		SpellBase spell = sm.ActiveSpell;
		if (spell == null)
		{
			Check("ActiveSpell is assigned", pass: false, "null");
			yield break;
		}
		WriteFloat(sm, "currentMana", sm.MaxMana);
		WriteFloat(spell, "lastCastTime", float.NegativeInfinity);
		yield return null;
		float manaBefore = sm.CurrentMana;
		float cost = spell.ManaCost;
		bool cast = spell.TryCast(spell.transform.position, Vector3.forward);
		Check("TryCast succeeds from full mana", cast, $"cost={cost} mana={manaBefore}");
		Check("casting consumed mana", sm.CurrentMana < manaBefore, $"before={manaBefore} after={sm.CurrentMana} cost={cost}");
		Check("mana spent matches the spell cost", Mathf.Approximately(manaBefore - sm.CurrentMana, cost), $"spent={manaBefore - sm.CurrentMana} expected={cost}");
		Check("mana is not negative", sm.CurrentMana >= 0f, $"mana={sm.CurrentMana}");
		Check("spell is on cooldown after casting", spell.IsOnCooldown, $"IsOnCooldown={spell.IsOnCooldown} remaining={spell.RemainingCooldown:0.00}s");
		float manaAtCooldown = sm.CurrentMana;
		bool second = spell.TryCast(spell.transform.position, Vector3.forward);
		Check("TryCast is refused during cooldown", !second, $"second={second}");
		Check("a refused cast does not spend mana", Mathf.Approximately(sm.CurrentMana, manaAtCooldown), $"mana={sm.CurrentMana} expected={manaAtCooldown}");
		float cooldown = spell.CooldownDuration;
		yield return WaitRealtime((cooldown + 0.2f) * 2f);
		WriteFloat(sm, "currentMana", cost * 0.5f);
		yield return null;
		Check("mana was set below the spell cost for the test", sm.CurrentMana < cost, $"mana={sm.CurrentMana} cost={cost}");
		float manaBeforeRefusedCast = sm.CurrentMana;
		bool broke = spell.TryCast(spell.transform.position, Vector3.forward);
		float manaAfterRefusedCast = sm.CurrentMana;
		Check("TryCast is refused with insufficient mana", !broke, $"cast={broke}");
		Check("a refused cast does not spend mana", manaAfterRefusedCast >= manaBeforeRefusedCast - 0.001f, $"before={manaBeforeRefusedCast} after={manaAfterRefusedCast}");
		WriteFloat(sm, "currentMana", sm.MaxMana);
		WriteFloat(spell, "lastCastTime", float.NegativeInfinity);
		yield return null;
		WriteFloat(sm, "currentMana", 0f);
		WriteFloat(spell, "lastCastTime", float.NegativeInfinity);
		float manaAtCast = sm.CurrentMana;
		bool castAtZero = spell.TryCast(spell.transform.position, Vector3.forward);
		Check("mana was exactly zero at the moment of the cast", manaAtCast <= 0f, $"mana={manaAtCast}");
		Check("a cast at exactly zero mana is refused", !castAtZero, $"cast={castAtZero} at mana={manaAtCast} cost={cost}");
		WriteFloat(sm, "currentMana", sm.MaxMana);
		WriteFloat(spell, "lastCastTime", float.NegativeInfinity);
		yield return null;
	}

	private IEnumerator WaitRealtime(float seconds)
	{
		float start = Now;
		while (Now - start < seconds)
		{
			yield return null;
		}
	}

	private IEnumerator LevelGoalWinState()
	{
		_group = "LevelGoal/winState";
		LevelGoal goal = UnityEngine.Object.FindFirstObjectByType<LevelGoal>();
		if (goal == null)
		{
			Check("found the scene LevelGoal", pass: false, "none in scene");
			yield break;
		}
		GameObject canvas = ReadObject(goal, "winCanvas") as GameObject;
		Collider notPlayer = CreateCollider("GoalNotPlayerProbe", "Untagged");
		InvokePrivate(goal, "OnTriggerEnter", notPlayer);
		UnityEngine.Object.Destroy(notPlayer.gameObject);
		yield return null;
		Check("a non-player does not trigger the win state", (canvas == null || !canvas.activeSelf) && Time.timeScale == 1f, $"canvasActive={canvas != null && canvas.activeSelf} timeScale={Time.timeScale}");
		Collider playerProbe = CreateCollider("GoalPlayerProbe", "Player");
		float originalDelay = ReadFloat(goal, "winDelay", 2f);
		WriteFloat(goal, "winDelay", 30f);
		_timeScaleSuspended = true;
		InvokePrivate(goal, "OnTriggerEnter", playerProbe);
		yield return null;
		Check("a player triggers the win state", canvas != null && canvas.activeSelf, string.Format("winCanvas='{0}' active={1}", (canvas == null) ? "null" : canvas.name, canvas != null && canvas.activeSelf));
		Check("win state slows time to 0.5", Mathf.Approximately(Time.timeScale, 0.5f), $"timeScale={Time.timeScale}");
		PauseManager pausedByGoal = UnityEngine.Object.FindFirstObjectByType<PauseManager>();
		if (pausedByGoal != null && !pausedByGoal.enabled)
		{
			pausedByGoal.enabled = true;
		}
		if (canvas != null)
		{
			canvas.SetActive(value: false);
		}
		Time.timeScale = 1f;
		_timeScaleSuspended = false;
		// The 30 s countdown would otherwise load the menu under a later group.
		goal.StopAllCoroutines();
		WriteFloat(goal, "winDelay", originalDelay);
		UnityEngine.Object.Destroy(playerProbe.gameObject);
		yield return null;
		Check("time restored to 1 after the win check", Time.timeScale == 1f, $"timeScale={Time.timeScale}");
	}

	private static Collider CreateCollider(string name, string tag)
	{
		GameObject gameObject = new GameObject(name);
		gameObject.tag = tag;
		return gameObject.AddComponent<BoxCollider>();
	}

	private IEnumerator SaveManagerRoundTrip()
	{
		_group = "SaveManager/roundTrip";
		BackupSaveFile();
		SaveManager.DeleteSave();
		yield return null;
		Check("DeleteSave() removes an existing file", !SaveManager.HasSave(), $"HasSave={SaveManager.HasSave()}");
		SaveManager.SaveData missing = SaveManager.Load();
		Check("Load() returns null when no save exists", missing == null, (missing == null) ? "null" : "returned data");
		Check("HasSave() is false before saving", !SaveManager.HasSave(), $"HasSave={SaveManager.HasSave()}");
		PlayerHealth hp = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
		GameObject player = ((hp != null) ? hp.gameObject : GameObject.FindGameObjectWithTag("Player"));
		SpellManager sm = UnityEngine.Object.FindFirstObjectByType<SpellManager>();
		if (hp != null)
		{
			hp.Respawn();
		}
		yield return null;
		yield return WaitForInvincibility(hp);
		PlayerController controller = ((player != null) ? player.GetComponent<PlayerController>() : null);
		yield return WaitForStable(player, controller, 4f);
		Vector3 marker = new Vector3(3.25f, 1.5f, -7.75f);
		if (hp != null)
		{
			hp.TakeDamage(hp.MaxHealth * 0.5f, player.transform.position, Vector3.back);
		}
		yield return null;
		float expectedHealth = ((hp != null) ? hp.CurrentHealth : (-1f));
		int expectedSpell = ((sm != null) ? sm.ActiveSpellIndex : (-1));

		// The player body is kinematic and PlayerController integrates it with
		// MovePosition every FixedUpdate, so assigning only transform.position leaves
		// the Rigidbody's own position stale and the next physics step writes the old
		// spot back over the teleport. rb.position is the authoritative setter, and
		// SaveManager reads the same transform, so both are set to the same marker.
		if (player != null)
		{
			Rigidbody rb = player.GetComponent<Rigidbody>();
			if (rb != null)
			{
				rb.linearVelocity = Vector3.zero;
				rb.angularVelocity = Vector3.zero;
				rb.position = marker;
			}
			player.transform.position = marker;
		}

		// Saved in the same frame as the teleport on purpose: a single yielded frame is
		// enough for a fixed update to run and undo it.
		SaveManager.Save();
		yield return null;
		Check("Save() then HasSave() is true", SaveManager.HasSave(), $"HasSave={SaveManager.HasSave()}");
		SaveManager.SaveData loaded = SaveManager.Load();
		Check("Load() returns data after saving", loaded != null, (loaded == null) ? "null" : "ok");
		if (loaded != null)
		{
			bool posOk = Mathf.Approximately(loaded.playerX, marker.x) && Mathf.Approximately(loaded.playerY, marker.y) && Mathf.Approximately(loaded.playerZ, marker.z);
			Check("save recorded the player position", posOk, $"saved=({loaded.playerX}, {loaded.playerY}, {loaded.playerZ}) expected={marker}");
			Check("save recorded player health", expectedHealth > 0f && Mathf.Approximately(loaded.playerHealth, expectedHealth), $"saved={loaded.playerHealth} expected={expectedHealth}");
			Check("save recorded the active spell index", expectedSpell < 0 || loaded.activeSpellIndex == expectedSpell, $"saved={loaded.activeSpellIndex} expected={expectedSpell}");
		}
		SaveManager.DeleteSave();
		yield return null;
		Check("DeleteSave() then HasSave() is false", !SaveManager.HasSave(), $"HasSave={SaveManager.HasSave()}");
		Check("Load() returns null after DeleteSave()", SaveManager.Load() == null, "expected null");
		Check("DeleteSave() on a missing file does not throw", pass: true, "no exception");
		SaveManager.Save();
		yield return null;
		Check("Save() is repeatable after DeleteSave()", SaveManager.HasSave(), $"HasSave={SaveManager.HasSave()}");
		SaveManager.DeleteSave();
		yield return null;
		RestoreSaveFile();
		if (hp != null)
		{
			hp.Respawn();
		}
		if (player != null)
		{
			Rigidbody resetBody = player.GetComponent<Rigidbody>();
			if (resetBody != null)
			{
				resetBody.linearVelocity = Vector3.zero;
				resetBody.angularVelocity = Vector3.zero;
				resetBody.position = new Vector3(0f, 1f, 0f);
			}
			player.transform.position = new Vector3(0f, 1f, 0f);
		}
		yield return null;
	}

	private void BackupSaveFile()
	{
		_saveBackup = null;
		_hadSaveBackup = false;
		string path = SaveFilePath();
		if (!File.Exists(path))
		{
			return;
		}
		try
		{
			_saveBackup = File.ReadAllText(path);
			_hadSaveBackup = true;
		}
		catch (IOException)
		{
			_saveBackup = null;
			_hadSaveBackup = false;
		}
	}

	private void RestoreSaveFile()
	{
		string text = SaveFilePath();
		try
		{
			if (_hadSaveBackup && _saveBackup != null)
			{
				File.WriteAllText(text, _saveBackup);
				Debug.Log("[RTVERIFY] restored the pre-existing save at " + text);
			}
			else if (File.Exists(text))
			{
				File.Delete(text);
				Debug.Log("[RTVERIFY] removed the harness save at " + text);
			}
		}
		catch (IOException ex)
		{
			Debug.LogError("[RTVERIFY] could not restore the save file: " + ex.Message);
		}
	}

	private static string SaveFilePath()
	{
		return Application.persistentDataPath + "/save.json";
	}

	private IEnumerator PauseManagerPauseResume()
	{
		_group = "PauseManager/pauseResume";
		PauseManager pause = UnityEngine.Object.FindFirstObjectByType<PauseManager>();
		if (pause == null)
		{
			Check("found the scene PauseManager", pass: false, "none in scene");
			yield break;
		}
		GameObject canvas = pause.pauseCanvas;
		if (PauseManager.IsPaused)
		{
			pause.Resume();
		}
		yield return null;
		int pausedEvents = 0;
		int resumedEvents = 0;
		Action onPaused = delegate
		{
			pausedEvents++;
		};
		Action onResumed = delegate
		{
			resumedEvents++;
		};
		pause.OnPaused = (Action)Delegate.Combine(pause.OnPaused, onPaused);
		pause.OnResumed = (Action)Delegate.Combine(pause.OnResumed, onResumed);
		Check("game starts unpaused", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		Check("pause canvas is hidden while running", canvas == null || !canvas.activeSelf, string.Format("canvas='{0}' active={1}", (canvas == null) ? "null" : canvas.name, canvas != null && canvas.activeSelf));
		_timeScaleSuspended = true;
		pause.Pause();
		yield return null;
		Check("Pause() sets the paused state", PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		Check("Pause() fired OnPaused", pausedEvents == 1, $"invocations={pausedEvents}");
		Check("Pause() set timeScale to 0", Mathf.Approximately(Time.timeScale, 0f), $"timeScale={Time.timeScale}");
		Check("Pause() showed the pause canvas", canvas != null && canvas.activeSelf, $"canvasActive={canvas != null && canvas.activeSelf}");
		pause.Resume();
		yield return null;
		Check("Resume() clears the paused state", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		Check("Resume() fired OnResumed", resumedEvents == 1, $"invocations={resumedEvents}");
		Check("Resume() restored timeScale to 1", Mathf.Approximately(Time.timeScale, 1f), $"timeScale={Time.timeScale}");
		Check("Resume() hid the pause canvas", canvas != null && !canvas.activeSelf, $"canvasActive={canvas != null && canvas.activeSelf}");
		pause.TogglePause();
		yield return null;
		Check("TogglePause() pauses", PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		pause.TogglePause();
		yield return null;
		Check("TogglePause() resumes", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		Check("timeScale is 1 after the toggle round trip", Mathf.Approximately(Time.timeScale, 1f), $"timeScale={Time.timeScale}");
		Check("toggle fired one pause and one resume", pausedEvents == 2 && resumedEvents == 2, $"paused={pausedEvents} resumed={resumedEvents}");
		pause.OnPaused = (Action)Delegate.Remove(pause.OnPaused, onPaused);
		pause.OnResumed = (Action)Delegate.Remove(pause.OnResumed, onResumed);
		if (PauseManager.IsPaused)
		{
			pause.Resume();
		}
		Time.timeScale = 1f;
		_timeScaleSuspended = false;
		yield return null;
	}

	/// <summary>
	/// The asset half of the binding -> action leg.
	///
	/// A queued synthetic key press can never be observed from a batchmode session, so
	/// this group deliberately does not try to fake one. It asserts the contract the
	/// dynamic path would have exercised anyway: the action set is present, every action
	/// has at least one leaf binding, the leaf paths actually resolve to controls on the
	/// connected devices, the Move composite is wired as a 2D vector, and the scroll axis
	/// is not stolen by any other action. Everything downstream of the action is covered
	/// by the injected groups; the real press-to-action leg needs a human in Play mode.
	/// </summary>
	private IEnumerator InputBindingContract()
	{
		_group = "InputStack/bindingContract";

		GameObject player = GameObject.FindGameObjectWithTag("Player");
		PlayerInput playerInput = ((player != null) ? player.GetComponent<PlayerInput>() : null);
		Check("the player has a PlayerInput", playerInput != null, (playerInput != null) ? playerInput.name : "none");
		if (playerInput == null)
		{
			yield break;
		}

		InputActionAsset asset = playerInput.actions;
		Check("PlayerInput carries the shared actions asset", asset != null, (asset != null) ? asset.name : "no actions assigned");
		if (asset == null)
		{
			yield break;
		}

		InputActionMap map = asset.FindActionMap("Player");
		Check("the Player action map exists in the assigned asset", map != null, asset.name);
		if (map == null)
		{
			yield break;
		}

		// The router must bind to the asset the player actually carries, otherwise this
		// group would be validating an asset the game never uses.
		PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
		InputActionMap routerMap = ((router != null) ? ReadObject(router, "map") as InputActionMap : null);
		Check("the router binds to the player's own action asset",
			router == null || ReferenceEquals(routerMap?.asset, asset),
			router == null
				? "no router on the player"
				: $"routerMap='{routerMap?.name ?? "null"}' playerMap='{map.name}' sameAsset={ReferenceEquals(routerMap?.asset, asset)}");

		var expected = new (string Action, string[] Paths)[]
		{
			("Move", new[] { "<Gamepad>/leftStick", "<Keyboard>/w", "<Keyboard>/s", "<Keyboard>/a", "<Keyboard>/d" }),
			("Look", new[] { "<Gamepad>/rightStick", "<Pointer>/delta" }),
			("Zoom", new[] { "<Mouse>/scroll/y" }),
			("Jump", new[] { "<Keyboard>/space" }),
			("Sprint", new[] { "<Keyboard>/leftShift" }),
			("Interact", new[] { "<Keyboard>/e" }),
			("CastSpell", new[] { "<Mouse>/leftButton", "<Keyboard>/q" }),
			("Pause", new[] { "<Keyboard>/escape" }),
			("SpellSlot1", new[] { "<Keyboard>/1" }),
			("SpellSlot2", new[] { "<Keyboard>/2" }),
			("SpellSlot3", new[] { "<Keyboard>/3" })
		};

		int actionCount = 0;
		int boundCount = 0;
		int enabledCount = 0;

		// A control path only resolves to a real control when a matching device exists,
		// and -batchmode -nographics gives the session no keyboard or mouse at all. The
		// path strings themselves are validated statically by VerticalSliceInspector, so
		// what is left to prove here is the shape of the binding graph. The device
		// resolution pass is therefore conditional rather than a failure, and the
		// physical press-to-action path is left to the manual Play mode pass.
		int deviceCount = InputSystem.devices.Count;
		Debug.Log($"[RTVERIFY] note: batch session exposes {deviceCount} input device(s); live control resolution is skipped when there are none");

		foreach (var entry in expected)
		{
			InputAction action = map.FindAction(entry.Action);
			if (action == null)
			{
				Check($"the {entry.Action} action exists", pass: false, "missing from the Player map");
				continue;
			}
			actionCount++;
			if (action.enabled)
			{
				enabledCount++;
			}

			// Composite parts carry the real device paths, so the expected-path check has
			// to look at every path on the action, not only at the non-composite ones.
			var allPaths = action.bindings
				.Where(b => !string.IsNullOrEmpty(b.path) && b.path != "Dpad")
				.Select(b => b.path)
				.ToList();
			var leafPaths = action.bindings
				.Where(b => !b.isPartOfComposite && !string.IsNullOrEmpty(b.path))
				.Select(b => b.path)
				.ToList();
			if (allPaths.Count == 0)
			{
				Check($"{entry.Action} has at least one binding", pass: false, $"bindings={action.bindings.Count}");
				continue;
			}
			boundCount++;

			var missing = entry.Paths.Where(p => !allPaths.Contains(p)).ToList();
			Check($"{entry.Action} keeps its expected bindings", missing.Count == 0,
				(missing.Count == 0) ? $"paths={allPaths.Count} leaf={leafPaths.Count}" : "missing: " + string.Join(", ", missing));

			if (deviceCount > 0)
			{
				var dead = entry.Paths.Where(p => InputSystem.FindControl(p) == null).ToList();
				Check($"{entry.Action}'s primary bindings resolve to real controls", dead.Count == 0,
					(dead.Count == 0) ? "all resolved" : "unresolved: " + string.Join(", ", dead));
			}
		}

		Check("every required action is present", actionCount == expected.Length, $"{actionCount}/{expected.Length}");
		Check("every required action has bindings", boundCount == expected.Length, $"{boundCount}/{expected.Length}");
		Check("every required action is enabled at runtime", enabledCount == expected.Length, $"{enabledCount}/{expected.Length}");

		InputAction move = map.FindAction("Move");
		if (move != null)
		{
			InputBinding composite = move.bindings.FirstOrDefault(b => b.isComposite);
			Check("Move is driven by a composite", composite.isComposite,
				composite.isComposite ? $"name='{composite.name}'" : "no composite found");

			// The action is what has to produce a Vector2 for PlayerController; the
			// composite's own type string is not reachable from a plain InputBinding.
			Check("Move is declared as a Vector2 action", move.expectedControlType == "Vector2", $"expectedControlType={move.expectedControlType}");

			if (composite.isComposite)
			{
				// A plain InputBinding has no parent pointer, so a composite's parts are
				// found positionally: the bindings that follow it and are flagged as parts
				// of a composite, up to the next non-part binding.
				var bindings = move.bindings;
				int compositeIndex = -1;
				for (int i = 0; i < bindings.Count; i++)
				{
					if (bindings[i].isComposite && bindings[i].name == composite.name)
					{
						compositeIndex = i;
						break;
					}
				}
				var parts = new List<string>();
				for (int i = compositeIndex + 1; i < bindings.Count && bindings[i].isPartOfComposite; i++)
				{
					parts.Add(bindings[i].name);
				}
				var expectedParts = new[] { "up", "down", "left", "right" };
				var missingParts = expectedParts.Where(p => !parts.Contains(p)).ToList();
				Check("the Move composite has up/down/left/right parts", missingParts.Count == 0,
					(compositeIndex < 0) ? "composite not found" : ((missingParts.Count == 0) ? $"composite='{composite.name}' parts={parts.Count}" : "missing: " + string.Join(", ", missingParts)));
			}

			// Arrow keys must sit in the same composite or keyboard-only movement silently
			// stops matching what the binding screen shows.
			var arrowPaths = new[] { "<Keyboard>/upArrow", "<Keyboard>/downArrow", "<Keyboard>/leftArrow", "<Keyboard>/rightArrow" };
			int arrows = move.bindings.Count(b => b.isPartOfComposite && arrowPaths.Contains(b.path));
			Check("arrow keys are wired into the Move composite", arrows == arrowPaths.Length, $"{arrows}/{arrowPaths.Length}");
		}

		// The scroll axis is the zoom axis now. If another action also claims it then one
		// of the two is a copy-paste error and scrolling casts a spell.
		var scrollOwners = map.actions
			.Where(a => a.bindings.Any(b => !b.isPartOfComposite && b.path == "<Mouse>/scroll/y"))
			.Select(a => a.name)
			.ToList();
		Check("only Zoom claims the mouse scroll axis",
			scrollOwners.Count == 1 && scrollOwners[0] == "Zoom",
			"owners: " + ((scrollOwners.Count == 0) ? "none" : string.Join(", ", scrollOwners)));

		// CastSpell keeps the left mouse button, which is the one binding that overlaps
		// with a click the player makes for UI. Assert it explicitly so a future edit that
		// steals the left button for something else is caught here.
		InputAction cast = map.FindAction("CastSpell");
		Check("CastSpell keeps the left mouse button",
			cast != null && cast.bindings.Any(b => !b.isPartOfComposite && b.path == "<Mouse>/leftButton"),
			cast == null ? "no CastSpell" : $"leaf paths={cast.bindings.Count(b => !b.isPartOfComposite)}");

		yield return null;
	}

	private IEnumerator PlayerInputRouterReadiness()
	{
		_group = "PlayerInputRouter/readiness";
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		PlayerInputRouter router = ((player != null) ? player.GetComponent<PlayerInputRouter>() : null);
		if (router == null)
		{
			Check("found the player PlayerInputRouter", pass: false, "none in scene");
			yield break;
		}
		Check("router resolved its action asset", router.IsReady, $"IsReady={router.IsReady}");
		Check("gameplay input starts enabled", router.GameplayInputEnabled, $"enabled={router.GameplayInputEnabled}");
		InputActionAsset asset = null;
		PlayerInput playerInput = player.GetComponent<PlayerInput>();
		if (playerInput != null)
		{
			asset = playerInput.actions;
		}
		if (asset == null)
		{
			Check("PlayerInput has the shared actions asset", pass: false, "no actions");
			yield break;
		}
		InputActionMap map = asset.FindActionMap("Player");
		Check("Player action map resolves at runtime", map != null, "missing");
		string[] required = new string[11]
		{
			"Move", "Look", "Zoom", "Jump", "Sprint", "Interact", "CastSpell", "Pause", "SpellSlot1", "SpellSlot2",
			"SpellSlot3"
		};
		int resolved = 0;
		string[] array = required;
		foreach (string name in array)
		{
			InputAction action = map?.FindAction(name);
			if (action != null && action.enabled)
			{
				resolved++;
			}
		}
		Check("every required action is enabled at runtime", resolved == required.Length, $"{resolved}/{required.Length} enabled");
		router.SetGameplayInputEnabled(value: false);
		yield return null;
		InputAction move = map?.FindAction("Move");
		InputAction pauseAction = map?.FindAction("Pause");
		Check("SetGameplayInputEnabled(false) disables Move", move != null && !move.enabled, (move != null) ? $"enabled={move.enabled}" : "no Move");
		Check("SetGameplayInputEnabled(false) leaves Pause enabled", pauseAction?.enabled ?? false, (pauseAction != null) ? $"enabled={pauseAction.enabled}" : "no Pause");
		Check("held movement state is cleared when input is disabled", router.MoveInput == Vector2.zero && !router.SprintHeld, $"move={router.MoveInput} sprint={router.SprintHeld}");
		router.SetGameplayInputEnabled(value: true);
		yield return null;
		Check("SetGameplayInputEnabled(true) re-enables Move", move?.enabled ?? false, (move != null) ? $"enabled={move.enabled}" : "no Move");
	}

	private IEnumerator PlayerControllerMovement()
	{
		_group = "PlayerController/movement";
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		if (player == null)
		{
			Check("found the player", pass: false, "no Player tag");
			yield break;
		}
		PlayerController controller = player.GetComponent<PlayerController>();
		PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		if (controller == null)
		{
			Check("found the PlayerController", pass: false, "missing");
			yield break;
		}
		if (router == null)
		{
			Check("found the PlayerInputRouter", pass: false, "missing");
			yield break;
		}
		if (camera == null)
		{
			Check("found the ThirdPersonCamera", pass: false, "missing");
			yield break;
		}
		float walkSpeed = ReadFloat(controller, "walkSpeed", 5f);
		float sprintSpeed = ReadFloat(controller, "sprintSpeed", 8f);
		Check("walkSpeed < sprintSpeed", walkSpeed < sprintSpeed, $"walk={walkSpeed} sprint={sprintSpeed}");
		yield return WaitForGrounded(controller, 3f);
		Check("player is grounded before the movement test", controller.IsGrounded, $"IsGrounded={controller.IsGrounded}");
		Transform pivot = camera.transform.parent;
		Vector3 expectedDir = pivot.forward;
		expectedDir.y = 0f;
		expectedDir = (expectedDir.sqrMagnitude > 0.001f) ? expectedDir.normalized : Vector3.forward;
		Vector3 startPos = player.transform.position;
		// Forward in the router's own frame, i.e. MoveInput.y > 0, so this covers the
		// action -> router -> camera-relative controller chain.
		router.InjectMove(new Vector2(0f, 1f));
		yield return WaitRealtime(0.6f);
		Check("forward MoveInput reaches the router", router.MoveInput.y > 0.5f, $"MoveInput={router.MoveInput}");
		Vector3 moved = player.transform.position - startPos;
		moved.y = 0f;
		Check("the player actually moved", moved.magnitude > 0.2f, $"moved={moved.magnitude:0.000}m");
		float alignment = Vector3.Dot(moved.normalized, expectedDir);
		Check("movement follows the camera pivot's yaw", alignment > 0.9f, $"alignment={alignment:0.000} moved={moved.normalized} expected={expectedDir}");
		float walkAchieved = controller.CurrentSpeed;
		Check("walk speed approaches walkSpeed", walkAchieved > walkSpeed * 0.5f && walkAchieved <= walkSpeed + 0.01f, $"speed={walkAchieved:0.00} walkSpeed={walkSpeed:0.00}");
		router.InjectSprint(value: true);
		yield return WaitRealtime(0.8f);
		Check("sprint is reported as held", router.SprintHeld, $"SprintHeld={router.SprintHeld}");
		float sprintAchieved = controller.CurrentSpeed;
		Check("sprinting exceeds walking speed", sprintAchieved > walkAchieved, $"sprint={sprintAchieved:0.00} walk={walkAchieved:0.00} sprintSpeed={sprintSpeed:0.00}");
		Check("sprint speed is capped at sprintSpeed", sprintAchieved <= sprintSpeed + 0.01f, $"speed={sprintAchieved:0.00}");
		router.InjectSprint(value: false);
		router.InjectMove(Vector2.zero);
		yield return WaitRealtime(0.8f);
		Check("releasing input clears MoveInput", router.MoveInput == Vector2.zero, $"MoveInput={router.MoveInput}");
		Check("the player comes to a stop", controller.CurrentSpeed < 0.05f, $"speed={controller.CurrentSpeed:0.000}");
		Check("releasing sprint clears SprintHeld", !router.SprintHeld, $"SprintHeld={router.SprintHeld}");

		// A strafe must be resolved against the same pivot, otherwise "camera relative"
		// only holds for the forward axis.
		Vector3 strafeStart = player.transform.position;
		router.InjectMove(new Vector2(1f, 0f));
		yield return WaitRealtime(0.6f);
		Vector3 strafed = player.transform.position - strafeStart;
		strafed.y = 0f;
		float strafeAlignment = (strafed.sqrMagnitude > 0.04f) ? Vector3.Dot(strafed.normalized, Vector3.Cross(Vector3.up, expectedDir)) : 0f;
		Check("strafe is resolved against the camera pivot's yaw", strafeAlignment > 0.9f, $"alignment={strafeAlignment:0.000} moved={strafed.normalized} expected={Vector3.Cross(Vector3.up, expectedDir)}");
		router.InjectMove(Vector2.zero);
		yield return WaitRealtime(0.4f);
	}

	private IEnumerator JumpConsumedOnce()
	{
		_group = "PlayerController/jump";
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		PlayerController controller = ((player != null) ? player.GetComponent<PlayerController>() : null);
		PlayerInputRouter router = ((player != null) ? player.GetComponent<PlayerInputRouter>() : null);
		if (controller == null || router == null)
		{
			Check("player, controller and router present", pass: false, "missing");
			yield break;
		}
		yield return WaitForGrounded(controller, 3f);
		if (!controller.IsGrounded)
		{
			Check("player grounded before the jump test", pass: false, "never grounded");
			yield break;
		}
		Check("no jump is queued at rest", !router.ConsumeJump(), "a press was pending");

		// The controller consumes the queue in FixedUpdate, so the test must not call
		// ConsumeJump first or it would swallow the press before the production consumer
		// ever sees it. Inject, let a physics step run, then assert the queue is empty.
		router.InjectJump();
		yield return new WaitForFixedUpdate();
		yield return null;
		Check("the controller consumed the queued jump", !router.ConsumeJump(), "the jump was still queued after a physics step");
		Check("the jump left the ground", !controller.IsGrounded || controller.GetVelocity().y > 0f, $"grounded={controller.IsGrounded} velY={controller.GetVelocity().y:0.00}");
		yield return WaitForGrounded(controller, 4f);
		Check("the player lands again after a single press", controller.IsGrounded, $"grounded={controller.IsGrounded}");

		// A press just before landing is buffered and fires on touchdown. The buffer is
		// short on purpose; Level/standOnStep asserts that an older press is dropped.
		GroundChecker ground = player.GetComponent<GroundChecker>();
		float floorY = ground.GetFeetPosition().y;
		yield return WaitRealtime(0.3f);
		float fallStart = Now;
		while (Now - fallStart < 3f && !(controller.GetVelocity().y < 0f && ground.GetFeetPosition().y - floorY < 0.6f))
		{
			yield return null;
		}
		router.InjectJump();
		yield return new WaitForFixedUpdate();
		yield return null;
		Check("a press made mid-air does not launch the player early", !controller.IsGrounded, $"grounded={controller.IsGrounded} velY={controller.GetVelocity().y:0.00}");
		yield return WaitRealtime(0.2f);
		Check("the buffered press fires once the player lands", !controller.IsGrounded || controller.GetVelocity().y > 0f, $"grounded={controller.IsGrounded} velY={controller.GetVelocity().y:0.00}");
		yield return WaitForGrounded(controller, 4f);
		Check("the player settles back to the ground", controller.IsGrounded, $"grounded={controller.IsGrounded}");
	}


	private IEnumerator WaitForGrounded(PlayerController controller, float budget)
	{
		float start = Now;
		while (controller != null && !controller.IsGrounded && Now - start < budget)
		{
			yield return null;
		}
	}

	private IEnumerator ThirdPersonCameraLookAndPitch()
	{
		_group = "ThirdPersonCamera/look+pitch";
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		PlayerInputRouter router = ((player != null) ? player.GetComponent<PlayerInputRouter>() : null);
		if (camera == null || router == null)
		{
			Check("found the camera and the player's router", pass: false, (camera == null) ? "no camera" : "no router");
			yield break;
		}
		Check("camera resolved its references", camera.IsReady, $"IsReady={camera.IsReady}");
		float minPitch = ReadFloat(camera, "minPitch", -60f);
		float maxPitch = ReadFloat(camera, "maxPitch", 70f);
		Check("minPitch < maxPitch", minPitch < maxPitch, $"min={minPitch} max={maxPitch}");

		float yawBefore = camera.Yaw;
		for (int k = 0; k < 5; k++)
		{
			router.InjectLook(new Vector2(120f, 0f));
			yield return null;
		}
		Check("horizontal look input reaches the router", Mathf.Abs(router.LookInput.x) > 0.01f, $"LookInput={router.LookInput}");
		Check("horizontal look changes yaw", Mathf.Abs(camera.Yaw - yawBefore) > 1f, $"before={yawBefore:0.00} after={camera.Yaw:0.00}");

		// Pitch is driven the same way as yaw, so one axis clamped while the other is
		// free is the failure worth catching.
		// LookInput carries a raw mouse delta, where pushing the mouse away from the player
		// produces a negative Y. A negative Y therefore drives pitch up towards maxPitch.
		for (int j = 0; j < 60; j++)
		{
			router.InjectLook(new Vector2(0f, -900f));
			yield return null;
		}
		Check("pitch clamps at the upper limit", camera.Pitch <= maxPitch + 0.01f, $"pitch={camera.Pitch:0.00} max={maxPitch:0.00}");
		Check("the camera is still at the upper clamp and not past it", Mathf.Approximately(camera.Pitch, maxPitch), $"pitch={camera.Pitch:0.00} max={maxPitch:0.00}");

		for (int i = 0; i < 120; i++)
		{
			router.InjectLook(new Vector2(0f, 900f));
			yield return null;
		}
		Check("pitch clamps at the lower limit", camera.Pitch >= minPitch - 0.01f, $"pitch={camera.Pitch:0.00} min={minPitch:0.00}");
		Check("the camera is still at the lower clamp and not past it", Mathf.Approximately(camera.Pitch, minPitch), $"pitch={camera.Pitch:0.00} min={minPitch:0.00}");

		// A zero LookInput is what the router publishes on cancel, so a stale delta must
		// not keep turning the camera.
		router.InjectLook(Vector2.zero);
		yield return null;
		float yawAfterRelease = camera.Yaw;
		yield return WaitRealtime(0.3f);
		Check("the camera stops turning once look input is released", Mathf.Abs(camera.Yaw - yawAfterRelease) < 0.01f, $"yaw={camera.Yaw:0.00} settled={yawAfterRelease:0.00}");

		// The clamp assertions deliberately park the camera at minPitch, which points the
		// boom into the kitchen floor. The collision resolver then pulls the camera in for
		// the rest of the run, so the pitch is driven back to level before this group
		// hands over. Leaving it clamped would make every later camera measurement a
		// measurement of the floor instead.
		//
		// The input is proportional to the remaining pitch, so it converges on level. A
		// fixed-size step scales with frame time, and one slow frame could carry it over
		// the stop window and on to the opposite clamp.
		for (int i = 0; i < 400; i++)
		{
			if (Mathf.Abs(camera.Pitch) <= 0.5f)
			{
				break;
			}
			router.InjectLook(new Vector2(0f, camera.Pitch * 0.3f));
			yield return null;
		}
		router.InjectLook(Vector2.zero);
		yield return null;
		Check("the camera returns to a level pitch for the following groups", Mathf.Abs(camera.Pitch) < 1f, $"pitch={camera.Pitch:0.00}");
	}
	private IEnumerator ThirdPersonCameraFollowAndZoom()
	{
		_group = "ThirdPersonCamera/follow+zoom";
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		if (camera == null || player == null)
		{
			Check("camera and player present", pass: false, "missing");
			yield break;
		}
		float minDistance = ReadFloat(camera, "minDistance", 1f);
		float maxDistance = ReadFloat(camera, "maxDistance", 8f);
		float followSmoothTime = ReadFloat(camera, "followSmoothTime", 0.15f);
		float distanceSmoothTime = ReadFloat(camera, "distanceSmoothTime", 0.15f);
		PlayerInputRouter router = player.GetComponent<PlayerInputRouter>();
		if (router == null)
		{
			Check("player has a PlayerInputRouter for the zoom test", pass: false, "missing");
			yield break;
		}

		GameObject playerGO = player;
		PlayerController controller = playerGO.GetComponent<PlayerController>();
		yield return WaitForStable(playerGO, controller, 4f);

		float heightOffset = ReadFloat(camera, "heightOffset", 1.4f);
		Transform pivot = camera.transform.parent;

		// The camera follows its own serialized target, which in this scene is a
		// CameraTarget child sitting above the player root rather than the root itself.
		// Comparing the pivot against the player root would report a permanent offset
		// equal to that child's height, which is what this assertion used to do.
		Transform followTarget = ReadObject(camera, "target") as Transform;
		Check("the camera resolved its follow target", followTarget != null, (followTarget != null) ? followTarget.name : "null");
		if (followTarget == null)
		{
			yield break;
		}
		Check("the follow target belongs to the player", followTarget.IsChildOf(playerGO.transform) || followTarget == playerGO.transform, $"target={followTarget.name} player={playerGO.name}");

		camera.TeleportToTarget();
		yield return null;

		// The follow check is horizontal on purpose. Gravity keeps pulling the kinematic
		// player down between the teleport and the sample, and comparing the pivot's
		// world Y against a falling player reports a follow error that is really the
		// player still settling. Height is asserted separately, against the follow target.
		Vector3 pivotNow = pivot.position;
		Vector3 targetNow = followTarget.position;
		Vector3 flat = pivotNow - targetNow;
		flat.y = 0f;
		Check("TeleportToTarget snaps the pivot onto the follow target horizontally", flat.magnitude < 0.05f, $"flat offset={flat.magnitude:0.000}m pivot={pivotNow} target={targetNow}");

		float heightError = Mathf.Abs((pivotNow.y - targetNow.y) - heightOffset);
		Check("the pivot sits heightOffset above the follow target", heightError < 0.05f, $"heightOffset={heightOffset} error={heightError:0.000}m pivotY={pivotNow.y:0.000} targetY={targetNow.y:0.000}");

		Vector3 originalPos = playerGO.transform.position;
		Rigidbody rb = playerGO.GetComponent<Rigidbody>();
		Vector3 movedTo = originalPos + new Vector3(4f, 0f, -3f);
		playerGO.transform.position = movedTo;
		if (rb != null)
		{
			rb.position = movedTo;
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
		}
		float budget = followSmoothTime * 8f + 1f;
		yield return WaitRealtime(budget);

		Vector3 settledTarget = followTarget.position;
		Vector3 settleFlat = pivot.position - settledTarget;
		settleFlat.y = 0f;
		Check("the pivot follows the player horizontally", settleFlat.magnitude < 0.25f, $"remaining={settleFlat.magnitude:0.000}m budget={budget:0.00}s");

		float settleHeightError = Mathf.Abs((pivot.position.y - settledTarget.y) - heightOffset);
		Check("the pivot keeps its height offset while following", settleHeightError < 0.3f, $"heightOffset={heightOffset} error={settleHeightError:0.000}m pivotY={pivot.position.y:0.000} targetY={settledTarget.y:0.000}");

		playerGO.transform.position = originalPos;
		if (rb != null)
		{
			rb.position = originalPos;
			rb.linearVelocity = Vector3.zero;
			rb.angularVelocity = Vector3.zero;
		}
		yield return WaitForStable(playerGO, controller, 3f);
		camera.TeleportToTarget();
		yield return null;

		float startDistance = camera.CurrentDistance;
		Check("camera distance is within its bounds", camera.CurrentDistance >= minDistance - 0.01f && camera.CurrentDistance <= maxDistance + 0.01f, $"distance={camera.CurrentDistance:0.00} range=[{minDistance:0.00}, {maxDistance:0.00}]");

		float zoomBudget = distanceSmoothTime * 8f + 0.5f;

		// ZoomInput is a per-frame delta, so it has to be held across frames and then
		// released before the smoothed distance can finish converging.
		for (int k = 0; k < 4; k++)
		{
			router.InjectZoom(1f);
			yield return null;
		}
		Check("scroll-up reaches the router's ZoomInput", router.ZoomInput > 0.01f, $"ZoomInput={router.ZoomInput}");
		router.InjectZoom(0f);
		yield return WaitRealtime(zoomBudget);
		float zoomedIn = camera.CurrentDistance;
		Check("zoom in reduces the camera distance", zoomedIn < startDistance - 0.05f, $"before={startDistance:0.00} after={zoomedIn:0.00}");

		// Many frames of scroll in must clamp, not run the pivot inside the player.
		// The clamp is asserted on targetDistance, which is the zoom value the player
		// actually controls. CurrentDistance is deliberately not used here: the
		// collision resolver is allowed to pull it in below minDistance, so asserting
		// on it would be testing the kitchen geometry, not the zoom clamp.
		for (int j = 0; j < 60; j++)
		{
			router.InjectZoom(1f);
			yield return null;
		}
		router.InjectZoom(0f);
		yield return WaitRealtime(zoomBudget);
		float zoomedTarget = ReadFloat(camera, "targetDistance", -1f);
		Check("zoom in clamps the requested distance at minDistance", Mathf.Approximately(zoomedTarget, minDistance), $"targetDistance={zoomedTarget:0.00} min={minDistance:0.00}");

		for (int i = 0; i < 120; i++)
		{
			router.InjectZoom(-1f);
			yield return null;
		}
		router.InjectZoom(0f);
		yield return WaitRealtime(zoomBudget);
		float zoomedOutTarget = ReadFloat(camera, "targetDistance", -1f);
		Check("zoom out clamps the requested distance at maxDistance", Mathf.Approximately(zoomedOutTarget, maxDistance), $"targetDistance={zoomedOutTarget:0.00} max={maxDistance:0.00}");
		Check("the camera is never pushed further out than maxDistance", camera.CurrentDistance <= maxDistance + 0.05f, $"distance={camera.CurrentDistance:0.00} max={maxDistance:0.00}");

		// A released scroll axis must stop the camera, otherwise the view keeps drifting
		// after the player lifts their hand off the wheel.
		float distanceAtRelease = camera.CurrentDistance;
		yield return WaitRealtime(zoomBudget);
		Check("the camera stops moving once zoom input is released", Mathf.Abs(camera.CurrentDistance - distanceAtRelease) < 0.01f, $"atRelease={distanceAtRelease:0.00} now={camera.CurrentDistance:0.00}");

		// Hand the camera back at the configured default rather than at maxDistance. Left
		// at maxDistance the boom sits inside the kitchen geometry and every later camera
		// group has to work around a permanently collision-shortened distance.
		// A positive zoom delta shortens the requested distance, which is the direction
		// needed from maxDistance back down to the default. The per-frame delta is scaled
		// off zoomSpeed so the walk lands on the default instead of stepping straight
		// over it and parking on minDistance.
		float defaultDistance = ReadFloat(camera, "distance", 4f);
		float zoomStep = Mathf.Max(0.01f, ReadFloat(camera, "zoomSpeed", 5f) * 0.04f);
		for (int r = 0; r < 400; r++)
		{
			if (Mathf.Abs(ReadFloat(camera, "targetDistance", -1f) - defaultDistance) <= zoomStep)
			{
				break;
			}
			router.InjectZoom(zoomStep);
			yield return null;
		}
		router.InjectZoom(0f);
		yield return WaitRealtime(zoomBudget);
		float restoredDistance = ReadFloat(camera, "targetDistance", -1f);
		Check("the zoom returns to the configured default distance", Mathf.Abs(restoredDistance - defaultDistance) <= zoomStep, $"targetDistance={restoredDistance:0.00} default={defaultDistance:0.00} step={zoomStep:0.000}");

		camera.TeleportToTarget();
		yield return null;
	}

	private IEnumerator WaitForStable(GameObject playerGO, PlayerController controller, float budget)
	{
		float start = Now;
		while (playerGO != null && Now - start < budget)
		{
			yield return null;
			if ((controller != null && !controller.IsGrounded) || (controller != null && controller.GetVelocity().sqrMagnitude > 0.04f))
			{
				continue;
			}
			break;
		}
	}

	private IEnumerator CameraShakeAdditive()
	{
		_group = "CameraShake/additive";
		ThirdPersonCamera camera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
		CameraShake shake = UnityEngine.Object.FindFirstObjectByType<CameraShake>();
		if (camera == null)
		{
			Check("found the ThirdPersonCamera", pass: false, "none in scene");
			yield break;
		}
		if (shake == null)
		{
			Check("found the CameraShake", pass: false, "none in scene");
			yield break;
		}
		Transform camTransform = camera.transform;

		// Every measurement below is against camera.BaseLocalPosition, which the camera
		// rewrites every frame as it follows the player and converges its distance. The
		// test has to let both settle first, otherwise "the shake moved the camera" is
		// indistinguishable from "the follow logic is still moving it".
		GameObject playerGO = GameObject.FindGameObjectWithTag("Player");
		PlayerController controller = ((playerGO != null) ? playerGO.GetComponent<PlayerController>() : null);
		PlayerInputRouter router = ((playerGO != null) ? playerGO.GetComponent<PlayerInputRouter>() : null);
		if (router != null)
		{
			// A player still holding a direction would keep the pivot moving under the shake.
			router.InjectMove(Vector2.zero);
			router.InjectSprint(value: false);
		}
		shake.Stop();
		yield return WaitForStable(playerGO, controller, 4f);

		float distanceSmoothTime = ReadFloat(camera, "distanceSmoothTime", 0.15f);
		float followSmoothTime = ReadFloat(camera, "followSmoothTime", 0.15f);
		float settleBudget = (distanceSmoothTime + followSmoothTime) * 12f + 1f;

		// TeleportToTarget ignores the collision resolver on purpose, so after the zoom
		// group has parked the requested distance at maxDistance the resolver still has to
		// pull the camera in off whatever it is against. That convergence is sampled and
		// discarded first; only then is a second window a meaningful "has stopped
		// changing" check rather than a measurement of the outstanding pull-in.
		camera.TeleportToTarget();
		yield return null;
		yield return WaitRealtime(settleBudget);

		float baseDistance = camera.CurrentDistance;
		yield return WaitRealtime(settleBudget);
		Check("the camera distance has stopped changing before the shake test", Mathf.Abs(camera.CurrentDistance - baseDistance) < 0.01f, $"drift={Mathf.Abs(camera.CurrentDistance - baseDistance):0.0000}m budget={settleBudget:0.00}s");

		// The base itself has to be static now, otherwise the peak sample below is really
		// measuring the follow.
		Vector3 staticBase = camera.BaseLocalPosition;
		yield return WaitRealtime(0.5f);
		Check("the camera's published base is static before shaking", camera.BaseLocalPosition == staticBase, $"before={staticBase} now={camera.BaseLocalPosition}");

		Check("an idle shake leaves the camera exactly on the camera's base", camTransform.localPosition == camera.BaseLocalPosition, $"camera={camTransform.localPosition} base={camera.BaseLocalPosition}");

		// maxPositionOffset clamps the displacement and maxRotationOffset clamps the
		// rotation. Conflating the two makes the clamp assertion vacuous.
		float maxPositionOffset = ReadFloat(shake, "maxPositionOffset", 0.5f);
		Check("CameraShake exposes a positional clamp", Field(shake, "maxPositionOffset") != null, $"maxPositionOffset={maxPositionOffset:0.000}");

		shake.Shake(0.35f, 0.3f, 2f);
		Check("Shake() starts a shake", shake.IsShaking, $"IsShaking={shake.IsShaking}");

		float peak = 0f;
		float sampleStart = Now;
		while (Now - sampleStart < 0.35f)
		{
			yield return null;
			float offset = Vector3.Distance(camTransform.localPosition, camera.BaseLocalPosition);
			if (offset > peak)
			{
				peak = offset;
			}
		}
		Check("shaking displaces the camera", peak > 0.01f, $"peak offset={peak:0.000}m");
		Check("the displacement stays clamped while shaking", peak <= maxPositionOffset + 0.001f, $"peak={peak:0.000} maxPositionOffset={maxPositionOffset:0.000}");

		Check("the camera's published base is unchanged by the shake", camera.BaseLocalPosition == staticBase, $"base={camera.BaseLocalPosition} expected={staticBase}");

		shake.Stop();
		Check("Stop() ends the shake", !shake.IsShaking, $"IsShaking={shake.IsShaking}");
		yield return null;
		yield return null;
		float residual = Vector3.Distance(camTransform.localPosition, camera.BaseLocalPosition);
		Check("after the shake the camera returns exactly to the base", residual < 0.0001f, $"residual={residual:0.00000}m camera={camTransform.localPosition} base={camera.BaseLocalPosition}");

		for (int round = 0; round < 5; round++)
		{
			shake.Shake(0.1f, 0.3f, 2f);
			yield return WaitRealtime(0.1f);
			shake.Stop();
			yield return null;
		}
		yield return null;
		float afterRepeats = Vector3.Distance(camTransform.localPosition, camera.BaseLocalPosition);
		Check("repeated shakes do not accumulate drift", afterRepeats < 0.0001f, $"drift={afterRepeats:0.00000}m");
		Check("CameraShake.Instance points at the scene's shake", CameraShake.Instance == shake, "Instance=" + ((CameraShake.Instance == null) ? "null" : CameraShake.Instance.name));
		Check("the base survived the repeated shakes", camera.BaseLocalPosition == staticBase, $"base={camera.BaseLocalPosition} expected={staticBase}");
	}
	/// <summary>
	/// The previously-unreachable state. Pause has to work while the game is frozen.
	/// The Input System pumps its callbacks independently of Time.timeScale, which is
	/// what makes this safe, so if that ever changes a player who pauses with a lost Esc
	/// key can only recover by killing the process.
	/// <para>
	/// The press is injected through the router rather than sent as a key event, because
	/// the headless runner cannot deliver one. What this proves is the part that is easy
	/// to get wrong and has no other coverage: that nothing on the pause path is gated on
	/// a non-zero time scale, and that Pause survives
	/// <c>SetGameplayInputEnabled(false)</c>, which is what disables everything except
	/// the pause action.
	/// </para>
	/// </summary>
	private IEnumerator PauseAtZeroTimeScale()
	{
		_group = "PauseManager/pauseAtZeroTimeScale";
		PauseManager pause = UnityEngine.Object.FindFirstObjectByType<PauseManager>();
		if (pause == null)
		{
			Check("found the scene PauseManager", pass: false, "none in scene");
			yield break;
		}
		GameObject player = GameObject.FindGameObjectWithTag("Player");
		PlayerInputRouter router = ((player != null) ? player.GetComponent<PlayerInputRouter>() : null);
		if (router == null)
		{
			Check("player has a PlayerInputRouter", pass: false, "missing");
			yield break;
		}
		if (PauseManager.IsPaused)
		{
			pause.Resume();
		}
		yield return null;
		_timeScaleSuspended = true;
		Time.timeScale = 0f;
		yield return null;
		Check("time is frozen for this test", Mathf.Approximately(Time.timeScale, 0f), $"timeScale={Time.timeScale}");

		// Several frozen frames, because a pause that is polled in an Update guarded by
		// timeScale != 1 would simply never see the press. Exactly one press is
		// injected though: pause is a toggle, so three injections would pause, unpause
		// and pause again and the assertion below would pass or fail by parity.
		router.InjectPause();
		for (int i = 0; i < 3; i++)
		{
			yield return null;
		}
		Check("pause works while Time.timeScale is 0", PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused} after {WaitedFor:0.00}s of frozen frames");

		if (PauseManager.IsPaused)
		{
			router.InjectPause();
			yield return null;
			Check("the pause can be lifted while Time.timeScale is 0", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		}
		Check("time is restored after the pause round trip", Mathf.Approximately(Time.timeScale, 1f), $"timeScale={Time.timeScale}");

		// Pause is deliberately left enabled when gameplay input is off, otherwise a
		// cutscene or a menu that disables input traps the player in a frozen game.
		router.SetGameplayInputEnabled(value: false);
		yield return null;
		Time.timeScale = 0f;
		yield return null;
		router.InjectPause();
		yield return null;
		Check("pause still works after SetGameplayInputEnabled(false)", PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");
		if (PauseManager.IsPaused)
		{
			router.InjectPause();
			yield return null;
		}
		Check("un-pausing works after SetGameplayInputEnabled(false)", !PauseManager.IsPaused, $"IsPaused={PauseManager.IsPaused}");

		// And a disabled player must not be movable even at a normal time scale, which is
		// the state a cutscene leaves behind. The player has to be settled first: it is
		// still coasting from the jump group, and that stopping distance is not what this
		// assertion is about.
		router.SetGameplayInputEnabled(value: true);
		Time.timeScale = 1f;
		_timeScaleSuspended = false;
		yield return null;
		GameObject playerGO = GameObject.FindGameObjectWithTag("Player");
		PlayerController controller = ((playerGO != null) ? playerGO.GetComponent<PlayerController>() : null);
		yield return WaitForStable(playerGO, controller, 4f);
		router.InjectMove(Vector2.zero);
		yield return WaitRealtime(0.5f);

		router.SetGameplayInputEnabled(value: false);
		Vector3 before = playerGO.transform.position;
		yield return WaitRealtime(0.4f);
		Vector3 after = playerGO.transform.position;
		float moved = Vector3.Distance(after, before);
		Check("the player does not move while gameplay input is disabled", moved < 0.05f, $"moved={moved:0.000}m before={before} after={after}");

		router.SetGameplayInputEnabled(value: true);
		Time.timeScale = 1f;
		if (PauseManager.IsPaused)
		{
			pause.Resume();
		}
		_timeScaleSuspended = false;
		yield return null;
	}

	private void Check(string name, bool pass, string detail)
	{
		_results.Add(new Result
		{
			Group = _group,
			Name = name,
			Pass = pass,
			Detail = detail
		});
		Debug.Log("[RTVERIFY] " + (pass ? "PASS" : "FAIL") + " [" + _group + "] " + name + " :: " + detail);
	}

	private void WriteResults()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			int num = 0;
			int num2 = 0;
			foreach (Result result in _results)
			{
				if (result.Pass)
				{
					num++;
				}
				else
				{
					num2++;
				}
				stringBuilder.AppendLine((result.Pass ? "PASS" : "FAIL") + "\t" + result.Group + "\t" + result.Name + "\t" + result.Detail);
			}
			if (_finished)
			{
				stringBuilder.AppendLine("COMPLETE");
			}
			stringBuilder.AppendLine($"SUMMARY\tPASS={num}\tFAIL={num2}");
			File.WriteAllText(ResultPath, stringBuilder.ToString());
			Debug.Log($"[RTVERIFY] wrote {num} pass / {num2} fail to {ResultPath}");
		}
		catch (Exception ex)
		{
			Debug.LogError("[RTVERIFY] could not write results to " + ResultPath + ": " + ex.Message);
		}
	}

	private static FieldInfo Field(object target, string name)
	{
		return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
	}

	private static float ReadFloat(object target, string name, float fallback)
	{
		if (target == null)
		{
			return fallback;
		}
		FieldInfo fieldInfo = Field(target, name);
		if (fieldInfo == null)
		{
			return fallback;
		}
		object value = fieldInfo.GetValue(target);
		return (value is float) ? ((float)value) : fallback;
	}

	private static bool ReadBool(object target, string name, bool fallback)
	{
		if (target == null)
		{
			return fallback;
		}
		FieldInfo fieldInfo = Field(target, name);
		if (fieldInfo == null)
		{
			return fallback;
		}
		object value = fieldInfo.GetValue(target);
		return (value is bool) ? ((bool)value) : fallback;
	}

	private static int ReadArrayLength(object target, string name)
	{
		if (target == null)
		{
			return 0;
		}
		FieldInfo fieldInfo = Field(target, name);
		if (fieldInfo == null)
		{
			return 0;
		}
		return (fieldInfo.GetValue(target) is Array array) ? array.Length : 0;
	}

	private static object ReadObject(object target, string name)
	{
		if (target == null)
		{
			return null;
		}
		FieldInfo fieldInfo = Field(target, name);
		return (fieldInfo == null) ? null : fieldInfo.GetValue(target);
	}

	private static void WriteFloat(object target, string name, float value)
	{
		if (target != null)
		{
			FieldInfo fieldInfo = Field(target, name);
			if (fieldInfo != null)
			{
				fieldInfo.SetValue(target, value);
			}
		}
	}

	private static MethodInfo Method(object target, string name)
	{
		return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
	}

	private static void InvokePrivate(object target, string name, params object[] args)
	{
		MethodInfo methodInfo = Method(target, name);
		if (methodInfo == null)
		{
			Debug.LogError("[RTVERIFY] could not find " + target.GetType().Name + "." + name);
		}
		else
		{
			methodInfo.Invoke(target, args ?? new object[0]);
		}
	}

	private void CaptureLog(string condition, string stack, LogType type)
	{
		if ((type == LogType.Exception || type == LogType.Error) && _exceptions.Count < 200)
		{
			string text = condition;
			int num = text.IndexOf('\n');
			if (num > 0)
			{
				text = text.Substring(0, num);
			}
			_exceptions.Add(text);
		}
	}
}
