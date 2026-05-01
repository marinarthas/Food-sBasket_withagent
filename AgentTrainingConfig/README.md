# FoodsBasket ML Setup

## Important

This project currently does not show `com.unity.ml-agents` in `Packages/manifest.json`.
Before Unity can compile `FoodsBasketTrainingAgent.cs`, add the ML-Agents package to this project.

## After adding the package

1. Open `SampleScene`.
2. Select `GameSystems` and keep `Training Mode` enabled.
3. Add `FoodsBasketTrainingEnvironment` to `GameSystems`.
4. Add `Behavior Parameters`, `Decision Requester`, and `FoodsBasketTrainingAgent` to a new child object such as `TrainingAgent`.
5. In `Behavior Parameters`:
   - Behavior Name: `FoodsBasketPPO`
   - Space Size: `1`
   - Branch 0 Size: `2`
6. Set the environment reference on the agent script.
7. Use the YAML in `AgentTrainingConfig/foodsbasket_ppo.yaml`.

## Train

```powershell
mlagents-learn AgentTrainingConfig/foodsbasket_ppo.yaml --run-id=foodsbasket_ppo_01
```

Then press Play in Unity.
