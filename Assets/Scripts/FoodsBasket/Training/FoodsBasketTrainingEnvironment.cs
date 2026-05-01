using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace FoodsBasketGame.Training
{
    public class FoodsBasketTrainingEnvironment : MonoBehaviour
    {
        [SerializeField] private FoodsBasketGameController controller;
        [SerializeField] private float maxEpisodeDuration = 180f;
        [SerializeField] private float maxTimeToCatch = 4f;
        [SerializeField] private float earlyDecisionTimeToCatch = 3.2f;
        [SerializeField] private float finalDecisionTimeToCatch = 1.4f;
        [SerializeField] private bool debugLogs = true;

        [Header("Reward Settings")]
        [SerializeField] private float maxDurationReward = 0.15f;
        [SerializeField] private float noCatchEpisodePenalty = -0.35f;
        [SerializeField] private float veryHighShotRatioPenalty = -0.15f;
        [SerializeField] private float highShotRatioPenalty = -0.05f;
        [SerializeField] private float heartLossPenalty = -2.75f;
        [SerializeField] private float overflowCatchPenalty = -0.75f;
        [SerializeField] private float baseCatchReward = 0.05f;
        [SerializeField] private float healthyCatchReward = 0.45f;
        [SerializeField] private float moderateCatchReward = 0.18f;
        [SerializeField] private float dangerousCatchPenalty = -0.12f;
        [SerializeField] private float lowBarCatchBonus = 0.18f;
        [SerializeField] private float mediumBarCatchBonus = 0.08f;
        [SerializeField] private float nearFullBarPenalty = -0.12f;
        [SerializeField] private float heartsDepletedPenalty = -5.0f;

        [Header("Live Episode Stats")]
        [SerializeField] private int episodeFoodsCaught;
        [SerializeField] private int episodeFoodsShot;
        [SerializeField] private int episodeHealthyCaught;
        [SerializeField] private int episodeModerateCaught;
        [SerializeField] private int episodeDangerousCaught;
        [SerializeField] private int episodeHealthyShot;
        [SerializeField] private int episodeModerateShot;
        [SerializeField] private int episodeDangerousShot;
        [SerializeField] private int episodeOverflowCatches;
        [SerializeField] private int episodeHeartsLost;
        [SerializeField] private float episodeShotRatio;

        [Header("Cumulative Training Stats")]
        [SerializeField] private int totalFoodsCaught;
        [SerializeField] private int totalFoodsShot;
        [SerializeField] private int totalHealthyCaught;
        [SerializeField] private int totalModerateCaught;
        [SerializeField] private int totalDangerousCaught;
        [SerializeField] private int totalHealthyShot;
        [SerializeField] private int totalModerateShot;
        [SerializeField] private int totalDangerousShot;
        [SerializeField] private int totalOverflowCatches;
        [SerializeField] private int totalHeartsLost;
        [SerializeField] private float totalShotRatio;

        private bool episodeEnded;
        private float pendingReward;
        private int episodeCounter;
        private string cachedEpisodeLogPath;

        public FoodsBasketGameController Controller => controller;
        public bool EpisodeEnded => episodeEnded;
        public float MaxEpisodeDuration => maxEpisodeDuration;
        public int CurrentEpisodeIndex => episodeCounter;

        private void Awake()
        {
            if (controller == null)
            {
                controller = FindFirstObjectByType<FoodsBasketGameController>();
            }

            EnsureEpisodeLogExists();

            if (debugLogs)
            {
                Debug.Log($"[TrainingEnv] Awake. Controller found: {controller != null}");
            }
        }

        private void Update()
        {
            if (controller == null || episodeEnded)
            {
                return;
            }

            if (controller.HeartsRemaining <= 0)
            {
                MarkEpisodeEnded(heartsDepletedPenalty, "hearts_depleted");
                return;
            }

            if (controller.ElapsedTime >= maxEpisodeDuration)
            {
                MarkEpisodeEnded(maxDurationReward, "max_duration_reached");
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        public void ResetEnvironment()
        {
            episodeEnded = false;
            pendingReward = 0f;
            episodeCounter++;
            ResetEpisodeStats();

            if (debugLogs)
            {
                Debug.Log($"[TrainingEnv] ResetEnvironment episode={episodeCounter}");
            }

            if (controller != null)
            {
                controller.ResetForTrainingEpisode();
            }
        }

        public FoodItem GetCurrentTargetFood()
        {
            FoodItem[] foods = FindObjectsByType<FoodItem>(FindObjectsSortMode.None);
            FoodItem earlyTarget = null;
            FoodItem finalTarget = null;
            float lowestEarlyY = float.MaxValue;
            float lowestFinalY = float.MaxValue;

            for (int i = 0; i < foods.Length; i++)
            {
                FoodItem food = foods[i];
                if (food == null || !food.IsDecisionPending)
                {
                    continue;
                }

                float timeToCatch = GetRawTimeToCatch(food);
                if (timeToCatch < 0f)
                {
                    continue;
                }

                float y = food.transform.position.y;
                if (food.DecisionCount <= 0)
                {
                    if (timeToCatch <= Mathf.Max(0.1f, earlyDecisionTimeToCatch) && y < lowestEarlyY)
                    {
                        lowestEarlyY = y;
                        earlyTarget = food;
                    }
                }
                else if (food.DecisionCount == 1)
                {
                    if (timeToCatch <= Mathf.Max(0.05f, finalDecisionTimeToCatch) && y < lowestFinalY)
                    {
                        lowestFinalY = y;
                        finalTarget = food;
                    }
                }
            }

            return finalTarget != null ? finalTarget : earlyTarget;
        }

        public bool TryShootTarget(FoodItem target)
        {
            if (target == null)
            {
                return false;
            }

            return target.TryShoot();
        }

        public bool CommitTargetToFall(FoodItem target)
        {
            if (target == null)
            {
                return false;
            }

            return target.CommitToFall();
        }

        public void RecordShot(FoodItem item)
        {
            if (item == null)
            {
                return;
            }

            episodeFoodsShot++;
            totalFoodsShot++;

            float totalLoad = GetFoodLoad(item);
            if (totalLoad <= 2f)
            {
                episodeHealthyShot++;
                totalHealthyShot++;
            }
            else if (totalLoad <= 4f)
            {
                episodeModerateShot++;
                totalModerateShot++;
            }
            else if (totalLoad >= 7f)
            {
                episodeDangerousShot++;
                totalDangerousShot++;
            }

            RefreshRatios();
        }

        public float ConsumePendingReward()
        {
            float reward = pendingReward;
            pendingReward = 0f;
            return reward;
        }

        public float[] GetNormalizedBars()
        {
            if (controller == null || controller.NutritionMeterSystem == null)
            {
                return new float[] { 0f, 0f, 0f };
            }

            NutritionMeterSystem nutrition = controller.NutritionMeterSystem;
            float maxValue = Mathf.Max(0.01f, nutrition.MaxValue);
            return new[]
            {
                nutrition.Glucose / maxValue,
                nutrition.Fats / maxValue,
                nutrition.Carbs / maxValue,
            };
        }

        public float GetHeartsNormalized()
        {
            if (controller == null)
            {
                return 0f;
            }

            return controller.HeartsRemaining / 5f;
        }

        public float GetElapsedTimeNormalized()
        {
            if (controller == null)
            {
                return 0f;
            }

            return Mathf.Clamp01(controller.ElapsedTime / Mathf.Max(1f, maxEpisodeDuration));
        }

        public float GetFallSpeedNormalized()
        {
            if (controller == null)
            {
                return 0f;
            }

            return Mathf.Clamp01((controller.CurrentFallSpeedMultiplier - 0.75f) / 0.8f);
        }

        public float GetSpawnRateNormalized()
        {
            if (controller == null || controller.FoodSpawner == null)
            {
                return 0f;
            }

            float interval = controller.FoodSpawner.GetCurrentSpawnIntervalForTraining();
            return 1f - Mathf.InverseLerp(0.70f, 2.4f, interval);
        }

        public float GetTargetHeightNormalized(FoodItem target)
        {
            if (target == null || controller == null || controller.FoodSpawner == null)
            {
                return 0f;
            }

            float spawnY = controller.FoodSpawner.SpawnY;
            float catchY = controller.CatchLineY;
            if (Mathf.Abs(spawnY - catchY) < 0.001f)
            {
                return 0f;
            }

            return Mathf.Clamp01((target.transform.position.y - catchY) / (spawnY - catchY));
        }

        public float GetTimeToCatchNormalized(FoodItem target)
        {
            float timeToCatch = GetRawTimeToCatch(target);
            if (timeToCatch < 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(timeToCatch / Mathf.Max(0.1f, maxTimeToCatch));
        }

        public float GetCurrentMaxBarNormalized()
        {
            float[] bars = GetNormalizedBars();
            return Mathf.Max(bars[0], bars[1], bars[2]);
        }

        public float GetProjectedMaxBarNormalized(FoodItem target)
        {
            if (target == null || controller == null || controller.NutritionMeterSystem == null)
            {
                return 0f;
            }

            NutritionMeterSystem nutrition = controller.NutritionMeterSystem;
            float maxValue = Mathf.Max(0.01f, nutrition.MaxValue);
            float projectedGlucose = (nutrition.Glucose + target.Definition.glucosePoints) / maxValue;
            float projectedFats = (nutrition.Fats + target.Definition.fatsPoints) / maxValue;
            float projectedCarbs = (nutrition.Carbs + target.Definition.carbsPoints) / maxValue;
            return Mathf.Max(projectedGlucose, projectedFats, projectedCarbs);
        }

        public bool WouldOverflow(FoodItem target)
        {
            if (target == null || controller == null || controller.NutritionMeterSystem == null)
            {
                return false;
            }

            NutritionMeterSystem nutrition = controller.NutritionMeterSystem;
            float maxValue = nutrition.MaxValue;
            return nutrition.Glucose + target.Definition.glucosePoints > maxValue ||
                   nutrition.Fats + target.Definition.fatsPoints > maxValue ||
                   nutrition.Carbs + target.Definition.carbsPoints > maxValue;
        }

        private void Subscribe()
        {
            if (controller == null)
            {
                return;
            }

            controller.FoodCaught += HandleFoodCaught;
            controller.HeartLost += HandleHeartLost;
            controller.TrainingEpisodeEnded += HandleEpisodeEnded;
        }

        private void Unsubscribe()
        {
            if (controller == null)
            {
                return;
            }

            controller.FoodCaught -= HandleFoodCaught;
            controller.HeartLost -= HandleHeartLost;
            controller.TrainingEpisodeEnded -= HandleEpisodeEnded;
        }

        private void HandleFoodCaught(FoodItem item, bool overflowed)
        {
            if (item == null)
            {
                return;
            }

            episodeFoodsCaught++;
            totalFoodsCaught++;

            float totalLoad = GetFoodLoad(item);
            if (totalLoad <= 2f)
            {
                episodeHealthyCaught++;
                totalHealthyCaught++;
            }
            else if (totalLoad <= 4f)
            {
                episodeModerateCaught++;
                totalModerateCaught++;
            }
            else if (totalLoad >= 7f)
            {
                episodeDangerousCaught++;
                totalDangerousCaught++;
            }

            if (overflowed)
            {
                episodeOverflowCatches++;
                totalOverflowCatches++;
                pendingReward += overflowCatchPenalty;
                RefreshRatios();
                return;
            }

            pendingReward += baseCatchReward;

            if (totalLoad <= 2f)
            {
                pendingReward += healthyCatchReward;
            }
            else if (totalLoad <= 4f)
            {
                pendingReward += moderateCatchReward;
            }
            else if (totalLoad >= 7f)
            {
                pendingReward += dangerousCatchPenalty;
            }

            float maxBar = GetCurrentMaxBarNormalized();
            if (maxBar <= 0.60f)
            {
                pendingReward += lowBarCatchBonus;
            }
            else if (maxBar <= 0.80f)
            {
                pendingReward += mediumBarCatchBonus;
            }
            else if (maxBar >= 0.95f)
            {
                pendingReward += nearFullBarPenalty;
            }

            RefreshRatios();
        }

        private void HandleHeartLost(int heartsRemaining)
        {
            episodeHeartsLost++;
            totalHeartsLost++;
            pendingReward += heartLossPenalty;

            if (debugLogs)
            {
                Debug.Log($"[TrainingEnv] Heart lost. Hearts remaining={heartsRemaining}");
            }
        }

        private void HandleEpisodeEnded()
        {
            MarkEpisodeEnded(heartsDepletedPenalty, "controller_training_episode_ended_event");
        }

        private void MarkEpisodeEnded(float terminalReward, string reason)
        {
            if (episodeEnded)
            {
                return;
            }

            episodeEnded = true;
            pendingReward += terminalReward;
            RefreshRatios();

            if (episodeFoodsCaught == 0)
            {
                pendingReward += noCatchEpisodePenalty;
            }

            if (episodeShotRatio >= 0.90f)
            {
                pendingReward += veryHighShotRatioPenalty;
            }
            else if (episodeShotRatio >= 0.75f)
            {
                pendingReward += highShotRatioPenalty;
            }

            bool won = reason == "max_duration_reached";
            WriteEpisodeLog(reason, won);

            if (debugLogs)
            {
                float elapsed = controller == null ? -1f : controller.ElapsedTime;
                int hearts = controller == null ? -1 : controller.HeartsRemaining;
                Debug.Log(
                    $"[TrainingEnv] Episode ended. Reason={reason}, elapsed={elapsed:F2}, hearts={hearts}, " +
                    $"caught={episodeFoodsCaught}, shot={episodeFoodsShot}, healthyCaught={episodeHealthyCaught}, moderateCaught={episodeModerateCaught}, dangerousCaught={episodeDangerousCaught}, " +
                    $"healthyShot={episodeHealthyShot}, moderateShot={episodeModerateShot}, dangerousShot={episodeDangerousShot}, " +
                    $"overflowCatches={episodeOverflowCatches}, heartLosses={episodeHeartsLost}, shotRatio={episodeShotRatio:F2}, pendingReward={pendingReward:F2}");
            }
        }

        private float GetFoodLoad(FoodItem item)
        {
            return item.Definition.glucosePoints + item.Definition.fatsPoints + item.Definition.carbsPoints;
        }

        private float GetRawTimeToCatch(FoodItem target)
        {
            if (target == null || controller == null)
            {
                return -1f;
            }

            float speed = target.Definition.moveSpeed * controller.CurrentFallSpeedMultiplier;
            if (speed <= 0.001f)
            {
                return maxTimeToCatch;
            }

            return Mathf.Max(0f, (target.transform.position.y - controller.CatchLineY) / speed);
        }

        private void ResetEpisodeStats()
        {
            episodeFoodsCaught = 0;
            episodeFoodsShot = 0;
            episodeHealthyCaught = 0;
            episodeModerateCaught = 0;
            episodeDangerousCaught = 0;
            episodeHealthyShot = 0;
            episodeModerateShot = 0;
            episodeDangerousShot = 0;
            episodeOverflowCatches = 0;
            episodeHeartsLost = 0;
            episodeShotRatio = 0f;
        }

        private void RefreshRatios()
        {
            int episodeDecisions = episodeFoodsCaught + episodeFoodsShot;
            episodeShotRatio = episodeDecisions > 0 ? (float)episodeFoodsShot / episodeDecisions : 0f;

            int totalDecisions = totalFoodsCaught + totalFoodsShot;
            totalShotRatio = totalDecisions > 0 ? (float)totalFoodsShot / totalDecisions : 0f;
        }

        private void EnsureEpisodeLogExists()
        {
            string logPath = GetEpisodeLogPath();
            string directory = Path.GetDirectoryName(logPath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!File.Exists(logPath))
            {
                File.WriteAllText(logPath, "timestamp,episode,reason,won,elapsed,heartsRemaining,caught,shot,healthyCaught,moderateCaught,dangerousCaught,healthyShot,moderateShot,dangerousShot,overflowCatches,heartLosses,shotRatio,pendingReward,totalCaught,totalShot,totalHeartLosses,totalShotRatio" + Environment.NewLine);
            }
        }

        private string GetEpisodeLogPath()
        {
            if (!string.IsNullOrEmpty(cachedEpisodeLogPath))
            {
                return cachedEpisodeLogPath;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            cachedEpisodeLogPath = Path.Combine(projectRoot, "TrainingLogs", "episode_results.csv");
            return cachedEpisodeLogPath;
        }

        private void WriteEpisodeLog(string reason, bool won)
        {
            try
            {
                EnsureEpisodeLogExists();
                float elapsed = controller == null ? -1f : controller.ElapsedTime;
                int hearts = controller == null ? -1 : controller.HeartsRemaining;
                string line = string.Join(",",
                    DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                    episodeCounter.ToString(CultureInfo.InvariantCulture),
                    reason,
                    won ? "1" : "0",
                    elapsed.ToString("F2", CultureInfo.InvariantCulture),
                    hearts.ToString(CultureInfo.InvariantCulture),
                    episodeFoodsCaught.ToString(CultureInfo.InvariantCulture),
                    episodeFoodsShot.ToString(CultureInfo.InvariantCulture),
                    episodeHealthyCaught.ToString(CultureInfo.InvariantCulture),
                    episodeModerateCaught.ToString(CultureInfo.InvariantCulture),
                    episodeDangerousCaught.ToString(CultureInfo.InvariantCulture),
                    episodeHealthyShot.ToString(CultureInfo.InvariantCulture),
                    episodeModerateShot.ToString(CultureInfo.InvariantCulture),
                    episodeDangerousShot.ToString(CultureInfo.InvariantCulture),
                    episodeOverflowCatches.ToString(CultureInfo.InvariantCulture),
                    episodeHeartsLost.ToString(CultureInfo.InvariantCulture),
                    episodeShotRatio.ToString("F4", CultureInfo.InvariantCulture),
                    pendingReward.ToString("F4", CultureInfo.InvariantCulture),
                    totalFoodsCaught.ToString(CultureInfo.InvariantCulture),
                    totalFoodsShot.ToString(CultureInfo.InvariantCulture),
                    totalHeartsLost.ToString(CultureInfo.InvariantCulture),
                    totalShotRatio.ToString("F4", CultureInfo.InvariantCulture));
                File.AppendAllText(GetEpisodeLogPath(), line + Environment.NewLine);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TrainingEnv] Failed to write episode log: {ex.Message}");
            }
        }
    }
}
