using UnityEngine;

namespace FoodsBasketGame
{
    [RequireComponent(typeof(SpriteRenderer))]
    [RequireComponent(typeof(Collider2D))]
    public class FoodItem : MonoBehaviour
    {
        private const int MaxDecisionsPerFood = 2;

        private FoodDefinition definition;
        private FoodsBasketGameController controller;
        private bool resolved;
        private bool passRewardGranted;
        private int decisionCount;
        private SpriteRenderer spriteRenderer;
        private BoxCollider2D boxCollider;

        public FoodDefinition Definition => definition;
        public bool IsDecisionLocked => decisionCount >= MaxDecisionsPerFood;
        public bool IsDecisionPending => !resolved && decisionCount < MaxDecisionsPerFood;
        public bool IsCommittedToFallPendingResolution => false;
        public int DecisionCount => decisionCount;

        public void Initialize(FoodsBasketGameController gameController, FoodDefinition foodDefinition)
        {
            controller = gameController;
            definition = foodDefinition;
            resolved = false;
            passRewardGranted = false;
            decisionCount = 0;

            spriteRenderer = GetComponent<SpriteRenderer>();
            spriteRenderer.sprite = foodDefinition.sprite;
            spriteRenderer.sortingOrder = 2;

            transform.localScale = Vector3.one * foodDefinition.visualScale;
            boxCollider = GetComponent<BoxCollider2D>();
            if (boxCollider != null && spriteRenderer.sprite != null)
            {
                boxCollider.size = spriteRenderer.sprite.bounds.size;
                boxCollider.offset = spriteRenderer.sprite.bounds.center;
            }

            gameObject.name = string.IsNullOrWhiteSpace(foodDefinition.displayName) ? "Food" : foodDefinition.displayName;
        }

        private void Update()
        {
            if (resolved || controller == null || !controller.IsPlaying)
            {
                return;
            }

            float speedMultiplier = controller.CurrentFallSpeedMultiplier;
            transform.position += Vector3.down * (definition.moveSpeed * speedMultiplier * Time.deltaTime);

            if (transform.position.y <= controller.CatchLineY)
            {
                resolved = true;
                controller.CatchFood(this);
                return;
            }

            if (transform.position.y < controller.DespawnY)
            {
                resolved = true;
                controller.OnFoodMissed(this);
                Destroy(gameObject);
            }
        }

        public bool CommitToFall()
        {
            if (resolved || controller == null || !controller.IsPlaying || decisionCount >= MaxDecisionsPerFood)
            {
                return false;
            }

            decisionCount++;
            return true;
        }

        public bool TryConsumePassReward()
        {
            if (resolved || passRewardGranted)
            {
                return false;
            }

            passRewardGranted = true;
            return true;
        }

        public bool TryShoot()
        {
            if (resolved || controller == null || !controller.IsPlaying)
            {
                return false;
            }

            decisionCount = MaxDecisionsPerFood;
            resolved = true;
            controller.OnFoodShot(this);
            Destroy(gameObject);
            return true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (resolved || controller == null || !controller.IsPlaying)
            {
                return;
            }

            if (!other.TryGetComponent(out BasketZone basketZone))
            {
                return;
            }

            resolved = true;
            basketZone.CatchFood(this);
        }

        public void PlaceInBasket(Vector3 localPosition, Transform basketTransform, int sortingOrder)
        {
            resolved = true;
            transform.SetParent(basketTransform, false);
            transform.localPosition = localPosition;
            transform.localRotation = Quaternion.identity;

            if (boxCollider != null)
            {
                boxCollider.enabled = false;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.sortingOrder = sortingOrder;
            }
        }
    }
}
