using FoodsBasketGame.Training;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace FoodsBasketGame.Training
{
    public class FoodsBasketTrainingAgent : Agent
    {
        [SerializeField] private FoodsBasketTrainingEnvironment environment;
        [Header("Reward Shaping")]
        [SerializeField] private float shootActionCost = -0.05f;
        [SerializeField] private float shootHealthyFoodPenalty = -0.24f;
        [SerializeField] private float shootModerateFoodPenalty = -0.10f;
        [SerializeField] private float shootOverspikeReward = 0.08f;
        [SerializeField] private float shootNearFullBarReward = 0.04f;
        [SerializeField] private float dontShootHealthyFoodReward = 0.08f;
        [SerializeField] private float dontShootModerateFoodReward = 0.03f;
        [SerializeField] private float dontShootDangerousFoodPenalty = -0.08f;
        [SerializeField] private bool debugLogs = true;

        private const int ObservationCount = 15;

        private bool endingEpisode;
        private bool loggedFirstObservation;
        private bool loggedFirstAction;

        public override void Initialize()
        {
            if (environment == null)
            {
                environment = FindFirstObjectByType<FoodsBasketTrainingEnvironment>();
            }

            if (debugLogs)
            {
                Debug.Log($"[TrainingAgent] Initialize. Environment found: {environment != null}");
            }
        }

        public override void OnEpisodeBegin()
        {
            endingEpisode = false;
            loggedFirstObservation = false;
            loggedFirstAction = false;

            if (debugLogs)
            {
                Debug.Log("[TrainingAgent] Episode begin.");
            }

            if (environment != null)
            {
                environment.ResetEnvironment();
            }
        }

        private void FixedUpdate()
        {
            if (environment == null || endingEpisode)
            {
                return;
            }

            if (environment.EpisodeEnded)
            {
                if (debugLogs)
                {
                    Debug.Log("[TrainingAgent] Episode ended flag detected in FixedUpdate.");
                }

                endingEpisode = true;
                AddReward(environment.ConsumePendingReward());
                EndEpisode();
                return;
            }

            if (environment.GetCurrentTargetFood() != null)
            {
                RequestDecision();
            }
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            if (!loggedFirstObservation && debugLogs)
            {
                Debug.Log("[TrainingAgent] CollectObservations called.");
                loggedFirstObservation = true;
            }

            if (environment == null)
            {
                for (int i = 0; i < ObservationCount; i++)
                {
                    sensor.AddObservation(0f);
                }
                return;
            }

            float[] bars = environment.GetNormalizedBars();
            sensor.AddObservation(bars[0]);
            sensor.AddObservation(bars[1]);
            sensor.AddObservation(bars[2]);
            sensor.AddObservation(environment.GetHeartsNormalized());
            sensor.AddObservation(environment.GetElapsedTimeNormalized());
            sensor.AddObservation(environment.GetFallSpeedNormalized());
            sensor.AddObservation(environment.GetSpawnRateNormalized());

            FoodItem target = environment.GetCurrentTargetFood();
            if (target == null)
            {
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                return;
            }

            sensor.AddObservation(1f);
            sensor.AddObservation(target.Definition.glucosePoints / 5f);
            sensor.AddObservation(target.Definition.fatsPoints / 5f);
            sensor.AddObservation(target.Definition.carbsPoints / 5f);
            sensor.AddObservation((target.Definition.glucosePoints + target.Definition.fatsPoints + target.Definition.carbsPoints) / 15f);
            sensor.AddObservation(environment.GetTargetHeightNormalized(target));
            sensor.AddObservation(environment.GetTimeToCatchNormalized(target));
            sensor.AddObservation(environment.GetProjectedMaxBarNormalized(target));
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            if (!loggedFirstAction && debugLogs)
            {
                Debug.Log($"[TrainingAgent] OnActionReceived called. Action={actions.DiscreteActions[0]}");
                loggedFirstAction = true;
            }

            if (environment == null)
            {
                EndEpisode();
                return;
            }

            if (endingEpisode)
            {
                return;
            }

            AddReward(environment.ConsumePendingReward());

            FoodItem target = environment.GetCurrentTargetFood();
            if (target == null)
            {
                if (environment.EpisodeEnded)
                {
                    endingEpisode = true;
                    AddReward(environment.ConsumePendingReward());
                    EndEpisode();
                }
                return;
            }

            float totalLoad = target.Definition.glucosePoints + target.Definition.fatsPoints + target.Definition.carbsPoints;
            float projectedMaxBar = environment.GetProjectedMaxBarNormalized(target);
            float currentMaxBar = environment.GetCurrentMaxBarNormalized();
            bool wouldOverflow = environment.WouldOverflow(target);
            bool overspikesBars = wouldOverflow || projectedMaxBar >= 0.92f;
            bool barsAlreadyHigh = currentMaxBar >= 0.75f;
            int action = actions.DiscreteActions[0];

            if (action == 1)
            {
                if (environment.TryShootTarget(target))
                {
                    environment.RecordShot(target);
                    AddReward(shootActionCost);

                    if (overspikesBars)
                    {
                        AddReward(shootOverspikeReward);
                    }
                    else if (barsAlreadyHigh && totalLoad >= 4f)
                    {
                        AddReward(shootNearFullBarReward);
                    }
                    else if (totalLoad <= 2f)
                    {
                        AddReward(shootHealthyFoodPenalty);
                    }
                    else if (totalLoad <= 4f)
                    {
                        AddReward(shootModerateFoodPenalty);
                    }
                }
            }
            else
            {
                if (environment.CommitTargetToFall(target) && target.TryConsumePassReward())
                {
                    if (totalLoad <= 2f && !overspikesBars)
                    {
                        AddReward(dontShootHealthyFoodReward);
                    }
                    else if (totalLoad <= 4f && projectedMaxBar <= 0.75f)
                    {
                        AddReward(dontShootModerateFoodReward);
                    }
                    else if (overspikesBars || (barsAlreadyHigh && totalLoad >= 5f))
                    {
                        AddReward(dontShootDangerousFoodPenalty);
                    }
                }
            }

            if (environment.EpisodeEnded)
            {
                endingEpisode = true;
                AddReward(environment.ConsumePendingReward());
                EndEpisode();
            }
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            var discreteActions = actionsOut.DiscreteActions;
            discreteActions[0] = 0;

            if (environment == null)
            {
                return;
            }

            FoodItem target = environment.GetCurrentTargetFood();
            if (target == null)
            {
                return;
            }

            if (environment.GetProjectedMaxBarNormalized(target) >= 0.85f)
            {
                discreteActions[0] = 1;
            }
        }
    }
}

