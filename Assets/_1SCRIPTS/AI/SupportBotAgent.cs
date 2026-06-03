using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;
using UnityEngine.AI;

public class SupportBotAgent : Agent
{
    [Header("References")]
    public NavMeshAgent navAgent;
    public BotSensor botSensor;

    [Header("Target")]
    public Transform player;

    [Header("Drop Points")]
    public ItemDropSpot[] dropSpots;
    public float dropInteractRange = 2.5f;

    [Header("Systems")]
    public HealthBar playerHealthBar;
    public SanityBar playerSanityBar;
    public BotStats botStats;
    public BatteryBar batteryBar;

    [Header("Pickup Settings")]
    public float interactRange = 2.0f;
    public int healAmount = 30;
    public int SanityRestoreAmount = 30;
    public int batteryRestoreAmount = 25;

    [Header("Flashlight / Combat")]
    public bool botFlashlightOn = true;
    public float attackRange = 6f;
    public LayerMask enemyLayer;
    public float attackBatteryDrain = 1f;

    [Header("Follow distances")]
    public float followDistance = 3f;
    public float softFollowDistance = 10f;
    public float hardFollowDistance = 20f;

    [Header("Reward Settings")]

    // Step
    public float rewardNearPlayer = 0.0002f;
    public float rewardSoftFollow = 0.0001f;
    public float penaltyTooFarSoft = -0.001f;
    public float penaltyTooFarHard = -0.01f;

    public float penaltyPerStep = -0.0001f;
    public float rewardForInterest = 0.0001f;

    // Health
    public float rewardPlayerHealPerPercent = 1.0f;
    public float penaltyPlayerDamagePerPercent = -2.0f;

    public float rewardSanityRestore = 0.05f;

    public float penaltyBotDamage = -0.2f;
    public float rewardTankDamage = 0.03f;

    // Combat
    public float rewardEnemyHit = 0.02f;
    public float rewardEnemyKill = 0.2f;
    public float penaltyAttackMiss = -0.02f;
    public float penaltyAttackOutOfRange = -0.005f;
    public float penaltyNoEnemyAttack = -0.01f;
    public float penaltyLowBatteryAttack = -0.02f;

    // Rune
    public float rewardRunePickup = 0.05f;
    public float rewardRuneDrop = 3.0f;

    // Battery
    public float rewardBatteryGain = 0.05f;
    public float penaltyBatteryWaste = -0.01f;

    // Support behaviour
    public float penaltyIgnoreCombat = -0.05f;
    public float rewardProtectPlayer = 0.05f;
    public float penaltySelfishBehaviour = -0.05f;

    // Actions
    public float penaltyInvalidAction = -0.01f;

    // Episode
    public float penaltyPlayerDeath = -10f;
    public float penaltyBotDeath = -5f;

    public float rewardSanityGainPerPercent = 0.5f;

    public float penaltyBotDamagePerPercent = -0.5f;
    public float rewardTankingForPlayer = 0.05f;


    [Header("State")]
    public bool hasRune = false;
    private Transform carriedRune;

    private float prevPlayerHp;
    private float prevBotHp;
    private float prevBattery;
    private float prevPlayerSanity;

    public BotHand botHand;
    public BotTorchLightDamage botTorch;
    public float pickupRange = 2f;

    [Header("Animation")]
    public Animator animator;

    [Header("Player performance")]
    private float playerDamageTakenRecently;
    private float playerMissesRecently;
    private float playerObjectiveProgress;

    private bool playerInCombat;
    private float objectiveTimeNormalized;

    private float combatTimer;
    private float objectiveTimer;

    private float supportNeed;

    [Header("World state")]
    private Transform cachedEnemy;
    private float distPlayerEnemy;
    private float distBotEnemy;
    private int enemyCount;

    public override void Initialize()
    {
        if (navAgent == null)
            navAgent = GetComponent<NavMeshAgent>();

        if (botSensor == null)
            botSensor = GetComponentInChildren<BotSensor>();

        if (botStats == null)
            botStats = GetComponent<BotStats>();

        if (player == null && botSensor != null && botSensor.player != null)
            player = botSensor.player;

        prevPlayerHp = GetPlayerHPPercent();
        prevBotHp = GetBotHPPercent();
        prevBattery = GetBatteryPercent();
        prevPlayerSanity = GetPlayerSanityPercent();

        if (botHand == null)
            botHand = GetComponent<BotHand>();

        if (botTorch == null)
            botTorch = GetComponentInChildren<BotTorchLightDamage>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

    }

    private void Update()
    {
        UpdateAnimator();
        UpdateSupportNeed();
        UpdateContextState();
    }


    // ============================================================
    // OBSERVATIONS
    // ============================================================
    public override void CollectObservations(VectorSensor sensor)
    {
        sensor.AddObservation(GetPlayerHPPercent());
        sensor.AddObservation(GetBotHPPercent());
        sensor.AddObservation(GetPlayerSanityPercent());
        sensor.AddObservation(GetBatteryPercent());

        sensor.AddObservation(botFlashlightOn ? 1f : 0f);
        sensor.AddObservation(hasRune ? 1f : 0f);

        float distToPlayer =
            player != null
            ? Vector3.Distance(transform.position, player.position)
            : hardFollowDistance;

        sensor.AddObservation(distToPlayer / hardFollowDistance);

        // ENEMY (JUŻ GOTOWE Z UPDATE)
        sensor.AddObservation(distBotEnemy / 20f);
        sensor.AddObservation(distPlayerEnemy / 20f);

        sensor.AddObservation(enemyCount / 5f);

        // pickup / rune zostają jak były
        Transform pickup = botSensor != null ? botSensor.GetNearestPickup(transform) : null;

        if (pickup != null)
        {
            float distPickup = Vector3.Distance(transform.position, pickup.position);
            sensor.AddObservation(distPickup / 20f);
            sensor.AddObservation(pickup.CompareTag("FIRSTAID") ? 1f : 0f);
            sensor.AddObservation(pickup.CompareTag("TABS") ? 1f : 0f);
            sensor.AddObservation(pickup.CompareTag("BATTERY") ? 1f : 0f);
        }
        else
        {
            sensor.AddObservation(1f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        Transform rune = botSensor != null ? botSensor.GetNearestRune(transform) : null;

        if (rune != null)
            sensor.AddObservation(Vector3.Distance(transform.position, rune.position) / 20f);
        else
            sensor.AddObservation(1f);

        sensor.AddObservation(ComputeDangerLevel());
        sensor.AddObservation(supportNeed);

        sensor.AddObservation(playerInCombat ? 1f : 0f);
        sensor.AddObservation(playerDamageTakenRecently);
        sensor.AddObservation(objectiveTimeNormalized);

        sensor.AddObservation(distPlayerEnemy < distBotEnemy ? 1f : 0f);
    }

    // ============================================================
    // ACTIONS
    // ============================================================
    public override void OnActionReceived(ActionBuffers actions)
    {
        int action = actions.DiscreteActions[0];


        Transform enemy = botSensor != null ? botSensor.GetNearestEnemy(transform) : null;
        Transform pickup = botSensor != null ? botSensor.GetNearestPickup(transform) : null;
        Transform rune = botSensor != null ? botSensor.GetNearestRune(transform) : null;


        Debug.Log("ACTION: " + action);

        switch (action)
        {

            case 0:
                // Move to player
                if (player != null)
                    MoveTo(player.position);
                break;

            case 1:
                // Move to enemy
                if (enemy != null)
                    MoveTo(enemy.position);
                break;

            case 2:
                {
                    // =========================
                    // VALIDATION
                    // =========================
                    if (botTorch == null)
                    {
                        AddReward(penaltyInvalidAction);
                        break;
                    }

                    if (enemy == null)
                    {
                        AddReward(penaltyNoEnemyAttack);
                        break;
                    }

                    float dist = Vector3.Distance(transform.position, enemy.position);

                    // enemy za daleko
                    if (dist > attackRange)
                    {
                        MoveTo(enemy.position);
                        AddReward(penaltyNoEnemyAttack);
                        break;
                    }

                    float battery = GetBatteryPercent();

                    // brak baterii DODAĆ WYŁĄCZANIE - USUNIĘTE W CELACH NAUKI
                    if (battery <= 0.05f)
                    {
                        AddReward(penaltyInvalidAction);
                        break;
                    }



                    // =========================
                    // DEBUG
                    // =========================

                    Debug.DrawRay(
                        transform.position + Vector3.up * 1.5f,
                        transform.forward * attackRange,
                        Color.red,
                        1f
                    );



                    // =========================
                    // SHOOT
                    // =========================

                    bool hit = botTorch.Shoot();

                    if (hit)
                    {
                        AddReward(rewardEnemyHit);

                        Simple3StateEnemy e =
                            enemy.GetComponentInParent<Simple3StateEnemy>();

                        if (e != null)
                        {
                            AddReward(rewardEnemyKill);
                        }

                        Debug.Log("HIT");
                    }
                    else
                    {
                        AddReward(penaltyAttackMiss);
                        Debug.Log("MISS");
                    }

                    break;
                }


            case 3:
                
                if (rune != null)
                    MoveTo(rune.position);
                TryPickup();
                break;

                /*

                case 4:
                    ItemDropSpot freeSpot = GetNearestFreeDropSpot();
                    if (freeSpot != null)
                        MoveTo(freeSpot.transform.position);
                    TryDropRune();
                    break;




                case 5:
                    {
                        Transform medkit = botSensor != null
                            ? botSensor.GetNearestPickupByTag(transform, "FIRSTAID")
                            : null;

                        if (medkit == null)
                        {
                            AddReward(penaltyInvalidAction); // brak celu
                            break;
                        }

                        float dist = Vector3.Distance(transform.position, medkit.position);

                        // 1. podejdź do apteczki
                        if (dist > interactRange)
                        {
                            MoveTo(medkit.position);
                            AddReward(rewardForInterest); // zachęta do podejścia
                            break;
                        }

                        // 2. sprawdź czy gracz jest dostępny
                        if (player == null || playerHealthBar == null)
                        {
                            break;
                        }

                        // 3. “E INTERACTION” -> heal gracza
                        float before = GetPlayerHPPercent();

                        playerHealthBar.healthSystem.Heal(healAmount);
                        playerHealthBar.UpdateHealthBar(playerHealthBar.healthSystem.GetHealthPercent());

                        float after = GetPlayerHPPercent();

                        // 4. reward tylko jeśli realnie pomógł
                        if (after > before)
                        {
                            AddReward(rewardPlayerHealPerPercent);
                        }

                        // 5. usuń apteczkę z mapy (zużyta)
                        Destroy(medkit.gameObject);

                        break;
                    }


                case 6:
                    {
                        Transform battery = botSensor != null
                            ? botSensor.GetNearestPickupByTag(transform, "BATTERY")
                            : null;

                        if (battery == null)
                        {
                            AddReward(penaltyInvalidAction);
                            break;
                        }

                        float dist = Vector3.Distance(transform.position, battery.position);

                        // 1. podejdź do baterii
                        if (dist > interactRange)
                        {
                            MoveTo(battery.position);
                            AddReward(rewardForInterest);
                            break;
                        }

                        // 2. sprawdź system
                        if (batteryBar == null || batteryBar.batterySystem == null)
                        {
                            break;
                        }

                        // 3. przed użyciem
                        float before = GetBatteryPercent();

                        // 4. “E INTERACTION” -> recharge battery
                        batteryBar.batterySystem.Heal(batteryRestoreAmount);
                        batteryBar.UpdateBatteryBar(batteryBar.batterySystem.GetBatteryPercent());

                        float after = GetBatteryPercent();

                        // 5. reward jeśli faktycznie wzrosło
                        if (after > before)
                        {
                            AddReward(rewardBatteryGain);
                        }

                        // 6. zużyj item
                        Destroy(battery.gameObject);

                        break;
                    }

                case 7:
                    {
                        Transform tabs = botSensor != null
                            ? botSensor.GetNearestPickupByTag(transform, "TABS")
                            : null;

                        if (tabs == null)
                        {
                            AddReward(penaltyInvalidAction);
                            break;
                        }

                        float dist = Vector3.Distance(transform.position, tabs.position);

                        // 1. podejdź do tabletek
                        if (dist > interactRange)
                        {
                            MoveTo(tabs.position);
                            AddReward(rewardForInterest);
                            break;
                        }

                        // 2. sprawdź sanity system
                        if (playerSanityBar == null || playerSanityBar.sanitySystem == null)
                        {
                            break;
                        }

                        // 3. przed użyciem
                        float before = GetPlayerSanityPercent();

                        // 4. “E INTERACTION” -> restore sanity
                        playerSanityBar.sanitySystem.Heal(SanityRestoreAmount);
                        playerSanityBar.UpdateSanityBar(playerSanityBar.sanitySystem.GetSanityPercent());

                        float after = GetPlayerSanityPercent();

                        // 5. reward jeśli faktycznie pomógł
                        if (after > before)
                        {
                            AddReward(rewardSanityRestore);
                        }

                        // 6. zużyj item
                        Destroy(tabs.gameObject);

                        break;
                    }
                */

        }
        Debug.Log("ML ACTION RECEIVED: " + action);
        ApplyRewards();
    }

    // ============================================================
    // PICKUP + DROP
    // ============================================================
    private void TryPickup()
    {
        if (botHand == null) return;
        if (botHand.HasItem()) return;

        Collider[] hits = Physics.OverlapSphere(transform.position, pickupRange);

        PickupItem bestRune = null;
        float bestDist = Mathf.Infinity;

        foreach (Collider hit in hits)
        {
            PickupItem item = hit.GetComponent<PickupItem>();

            if (item == null) continue;

            // TYLKO RUNY
            if (!item.CompareTag("RUNE")) continue;

            float d = Vector3.Distance(transform.position, item.transform.position);

            if (d < bestDist)
            {
                bestDist = d;
                bestRune = item;
            }
        }

        if (bestRune != null)
        {
            botHand.PickUp(bestRune);

            hasRune = true;
            carriedRune = bestRune.transform;

            AddReward(rewardRunePickup);
        }
    }

    private ItemDropSpot GetNearestFreeDropSpot()
    {
        ItemDropSpot best = null;
        float bestDist = Mathf.Infinity;

        foreach (var spot in dropSpots)
        {
            if (spot == null) continue;
            if (spot.IsOccupied()) continue;

            float d = Vector3.Distance(transform.position, spot.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = spot;
            }
        }

        return best;
    }
    private void TryDropRune()
    {
        if (botHand == null) return;
        if (!botHand.HasItem()) return;

        PickupItem item = botHand.GetItem();
        if (item == null) return;

        ItemDropSpot freeSpot = GetNearestFreeDropSpot();
        if (freeSpot == null) return;

        float dist = Vector3.Distance(transform.position, freeSpot.transform.position);

        if (dist <= dropInteractRange)
        {
            freeSpot.Interact();

            item.gameObject.tag = "RUNE_PLACED";

            AddReward(rewardRuneDrop);
        }
    }

    // ============================================================
    // MOVEMENT
    // ============================================================
    private void MoveTo(Vector3 position)
    {
        if (navAgent == null) return;

        navAgent.isStopped = false;

        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            navAgent.SetDestination(hit.position);
        else
            navAgent.SetDestination(position);
    }

    // ============================================================
    // DANGER LEVEL
    // ============================================================
    private float ComputeDangerLevel()
    {
        float hp = GetPlayerHPPercent();
        float battery = GetBatteryPercent();

        float dangerHP = 1f - hp;

        int enemyCount = botSensor != null ? botSensor.enemies.Count : 0;
        float dangerEnemies = Mathf.Clamp01(enemyCount / 5f);

        float dangerBattery = Mathf.Clamp01((0.3f - battery) / 0.3f);

        float danger = (0.5f * dangerHP) + (0.35f * dangerEnemies) + (0.15f * dangerBattery);

        return Mathf.Clamp01(danger);
    }

    // ============================================================
    // REWARDS
    // ============================================================
    private void ApplyRewards()
    {
        AddReward(penaltyPerStep);

        float currentPlayerHp = GetPlayerHPPercent();
        float currentBotHp = GetBotHPPercent();
        float currentBattery = GetBatteryPercent();
        float currentSanity = GetPlayerSanityPercent();

        // =====================================================
        // CONTEXT MULTIPLIER
        // =====================================================

        float contextMultiplier =
            Mathf.Lerp(1f, 3f, supportNeed);

        // =====================================================
        // FOLLOW PLAYER
        // =====================================================

        if (player != null)
        {
            float distToPlayer =
                Vector3.Distance(transform.position, player.position);

            // dobry support positioning
            if (distToPlayer <= followDistance)
            {
                AddReward(rewardNearPlayer);
            }
            else if (distToPlayer <= softFollowDistance)
            {
                AddReward(rewardSoftFollow);
            }

                // za daleko od playera
            if (distToPlayer > softFollowDistance)
            {
                AddReward(penaltyTooFarSoft);
            }

            // BARDZO źle gdy player potrzebował pomocy
            // a bot był daleko
            if (supportNeed > 0.6f &&
                distToPlayer > hardFollowDistance)
            {
                AddReward(penaltyTooFarHard);
            }
        }

        // =====================================================
        // PLAYER HP SUPPORT
        // =====================================================

        if (currentPlayerHp < prevPlayerHp)
        {
            float damageTaken =
                prevPlayerHp - currentPlayerHp;

            AddReward(
                damageTaken *
                penaltyPlayerDamagePerPercent
            );
        }

        // bot pomógł playerowi
        if (currentPlayerHp > prevPlayerHp)
        {
            float healed =
                currentPlayerHp - prevPlayerHp;

            AddReward(
                healed *
                rewardPlayerHealPerPercent
            );
        }

        // =====================================================
        // SANITY SUPPORT
        // =====================================================

        if (currentSanity > prevPlayerSanity)
        {
            float sanityGain =
                currentSanity - prevPlayerSanity;

            AddReward(
                sanityGain *
                rewardSanityGainPerPercent *
                contextMultiplier
            );
        }

        // =====================================================
        // BOT DAMAGE
        // =====================================================

        if (currentBotHp < prevBotHp)
        {
            float botDamage =
                prevBotHp - currentBotHp;

            AddReward(
                botDamage *
                penaltyBotDamagePerPercent
            );

            // bot chroni gracza
            if (
                supportNeed > 0.7f &&
                playerInCombat &&
                cachedEnemy != null &&
                distBotEnemy < distPlayerEnemy
            )
            {
                AddReward(rewardTankingForPlayer);
            }
        }

        // =====================================================
        // BATTERY MANAGEMENT
        // =====================================================

        // marnowanie baterii gdy nie ma zagrożenia
        if (botFlashlightOn)
        {
            Transform enemy =
                botSensor != null
                ? botSensor.GetNearestEnemy(transform)
                : null;

            if (enemy == null)
            {
                AddReward(penaltyBatteryWaste);
            }
        }

        // =====================================================
        // SELFISH BEHAVIOR
        // =====================================================

        if (player != null)
        {
            float distToPlayer =
                Vector3.Distance(
                    transform.position,
                    player.position
                );

            // player potrzebuje pomocy,
            // a bot sobie chodzi daleko
            if (supportNeed > 0.7f &&
                distToPlayer > 15f)
            {
                AddReward(penaltySelfishBehaviour);
            }
        }

        // =====================================================
        // COMBAT IGNORE PENALTY
        // =====================================================

        Transform nearestEnemy =
            botSensor != null
            ? botSensor.GetNearestEnemy(transform)
            : null;

        if (supportNeed > 0.7f &&
            nearestEnemy != null)
        {
            float enemyDistToPlayer =
                Vector3.Distance(
                    nearestEnemy.position,
                    player.position
                );

            // enemy blisko playera,
            // bot nic nie robi
            if (enemyDistToPlayer < 5f)
            {
                bool botNearEnemy =
                    Vector3.Distance(
                        transform.position,
                        nearestEnemy.position
                    ) < attackRange;
                float botDistToEnemy =
                    Vector3.Distance(
                    transform.position,
                    nearestEnemy.position
    );
                if (enemyDistToPlayer < 5f &&
                    botDistToEnemy < attackRange)
                {
                    AddReward(rewardProtectPlayer);
                }
                if (!botNearEnemy)
                {
                    AddReward(penaltyIgnoreCombat);
                }
            }
        }

        // =====================================================
        // SAVE PREVIOUS VALUES
        // =====================================================

        prevPlayerHp = currentPlayerHp;
        prevBotHp = currentBotHp;
        prevBattery = currentBattery;
        prevPlayerSanity = currentSanity;

        // =====================================================
        // END EPISODE
        // =====================================================

        if (currentPlayerHp <= 0.01f)
        {
            AddReward(penaltyPlayerDeath);
            EndEpisode();
        }

        if (currentBotHp <= 0.01f)
        {
            AddReward(penaltyBotDeath);
            EndEpisode();
        }
    }

    // ============================================================
    // GETTERS
    // ============================================================
    private float GetPlayerHPPercent()
    {
        if (playerHealthBar == null || playerHealthBar.healthSystem == null)
            return 1f;

        return Mathf.Clamp01(playerHealthBar.healthSystem.GetHealthPercent());
    }

    private float GetPlayerSanityPercent()
    {
        if (playerSanityBar == null || playerSanityBar.sanitySystem == null)
            return 1f;

        return Mathf.Clamp01(playerSanityBar.sanitySystem.GetSanityPercent());
    }

    private float GetBotHPPercent()
    {
        if (botStats == null || botStats.healthSystem == null)
            return 1f;

        return Mathf.Clamp01(botStats.GetHPPercent());
    }

    private float GetBatteryPercent()
    {
        if (batteryBar == null || batteryBar.batterySystem == null)
            return 1f;

        return Mathf.Clamp01(batteryBar.batterySystem.GetBatteryPercent());
    }

    // ============================================================
    // EPISODE RESET
    // ============================================================
    public override void OnEpisodeBegin()
    {
        if (botStats != null)
            botStats.ResetStats();

        if (hasRune && carriedRune != null)
        {
            carriedRune.SetParent(null);
            carriedRune = null;
            hasRune = false;
        }

        botFlashlightOn = false;

        prevPlayerHp = GetPlayerHPPercent();
        prevBotHp = GetBotHPPercent();
        prevBattery = GetBatteryPercent();
        prevPlayerSanity = GetPlayerSanityPercent();
    }

    // ============================================================
    // HEURISTIC
    // ============================================================
    private int lastAction = 0;

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var d = actionsOut.DiscreteActions;

        if (Input.GetKeyDown(KeyCode.Alpha1)) lastAction = 1;
        if (Input.GetKeyDown(KeyCode.Alpha2)) lastAction = 2;
        if (Input.GetKeyDown(KeyCode.Alpha3)) lastAction = 3;
        if (Input.GetKeyDown(KeyCode.Alpha4)) lastAction = 4;
        if (Input.GetKeyDown(KeyCode.Alpha5)) lastAction = 5;
        if (Input.GetKeyDown(KeyCode.Alpha6)) lastAction = 6;
        if (Input.GetKeyDown(KeyCode.Alpha7)) lastAction = 7;
        if (Input.GetKeyDown(KeyCode.Alpha0)) lastAction = 0;

        d[0] = lastAction;
    }

    // ============================================================
    // ANIMATIONS
    // ============================================================

    private void UpdateAnimator()
    {
        if (animator == null || navAgent == null) return;

        bool isMoving = navAgent.velocity.magnitude > 0.1f;

        animator.SetBool("IsWalking", isMoving);
        animator.SetBool("IsStanding", !isMoving);
    }

    // ============================================================
    // BOT BRAIN
    // ============================================================

    private void UpdateSupportNeed()
    {
        float hpNeed = (1f - GetPlayerHPPercent()) * 0.5f;
        float sanityNeed = (1f - GetPlayerSanityPercent()) * 0.2f;

        int enemyCount = botSensor != null
            ? botSensor.enemies.Count
            : 0;

        float enemyNeed = (enemyCount / 5f) * 0.3f;

        supportNeed = hpNeed + sanityNeed + enemyNeed;

        supportNeed = Mathf.Clamp01(supportNeed);
    }

    private void UpdateContextState()
    {
        cachedEnemy = botSensor != null
            ? botSensor.GetNearestEnemy(transform)
            : null;

        if (cachedEnemy != null && player != null)
        {
            distBotEnemy = Vector3.Distance(transform.position, cachedEnemy.position);
            distPlayerEnemy = Vector3.Distance(player.position, cachedEnemy.position);
        }
        else
        {
            distBotEnemy = 1f;
            distPlayerEnemy = 1f;
        }

        playerInCombat =
            cachedEnemy != null &&
            player != null &&
            distPlayerEnemy < 6f;

        objectiveTimer += Time.deltaTime;
        objectiveTimeNormalized = Mathf.Clamp01(objectiveTimer / 30f);

        if (playerInCombat)
            objectiveTimer = 0f;
    }

}