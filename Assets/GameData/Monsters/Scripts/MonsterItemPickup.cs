using UnityEngine;

namespace MiningSimulator.Ores
{
    // Independent of the corpse so destroying the monster cannot destroy its loot.
    public sealed partial class MonsterItemPickup : MonoBehaviour
    {
        private MonsterRewardData settings;
        private MiningItemData item;
        private int amount;
        private MiningItemSystem inventory;
        private CharacterHealth player;
        private MiningAudioManager audio;
        private Vector3 velocity;
        private float groundY, landedTime, pullSpeed;
        private bool landed;
        private Camera view;
        private Sprite icon;
        private bool pulling;
        private int activeIndex;
        private static readonly System.Collections.Generic.List<MonsterItemPickup> active = new(64);
        private static readonly NearbyLoot<(MiningItemData, Sprite, MonsterRewardData, CharacterHealth, MiningItemSystem)> stacks = new(64);
        private static int checkedFrame = -1;

        private void OnEnable()
        {
            activeIndex = active.Count;
            active.Add(this);
        }

        private void OnDisable()
        {
            int last = active.Count - 1;
            active[activeIndex] = active[last];
            active[activeIndex].activeIndex = activeIndex;
            active.RemoveAt(last);
            if (last == 0) stacks.Reset();
        }

        private static void StackIcons()
        {
            if (checkedFrame == Time.frameCount || Time.deltaTime <= 0f || RunCheckpoint.IsRestoring) return;
            checkedFrame = Time.frameCount;
            if (!stacks.Begin(active.Count, Time.deltaTime)) return;
            for (int i = 0; i < active.Count; i++)
            {
                var drop = active[i];
                if (!drop.landed || drop.pulling || !drop.settings || !drop.item ||
                    Time.time - drop.landedTime < drop.settings.groundWaitSeconds) continue;
                int target = stacks.FindOrAdd(i, drop.transform.position,
                    (drop.item, drop.icon, drop.settings, drop.player, drop.inventory));
                if (target < 0 || active[target].amount > int.MaxValue - drop.amount) continue;
                active[target].amount += drop.amount;
                drop.Recycle(); // OnDisable swaps the last entry into this slot.
                i--;
            }
        }

        private void Start() => WorldActorVisibility.Attach(gameObject);
        private SceneLootPool.Bucket lease;
        private UnityEngine.UI.Image image;
        private static readonly RaycastHit[] floorHits = new RaycastHit[16];

        internal void Recycle()
        {
            if (lease == null && !gameObject.activeSelf) return;
            SceneLootPool.Return(this, ref lease);
            settings = null; item = null; player = null; inventory = null;
            audio = null; view = null; icon = image.sprite = null;
            amount = 0; landed = pulling = false;
            velocity = default; landedTime = groundY = pullSpeed = 0;
        }

        public static MonsterItemPickup Spawn(MonsterRewardData settings, MonsterItemDrop drop, int count,
            Vector3 origin, CharacterHealth player, MiningItemSystem inventory,
            LayerMask groundLayers, MiningAudioManager audio)
        {
            var scene = player ? player.gameObject.scene : inventory ? inventory.gameObject.scene :
                UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var pickup = SceneLootPool.Rent<MonsterItemPickup>(scene, null, 128, out var bucket);
            pickup.lease = bucket;
            pickup.transform.position = origin;
            pickup.transform.localScale = Vector3.one * Mathf.Max(.01f, settings.iconSize);
            pickup.settings = settings; pickup.item = drop.item; pickup.amount = count;
            pickup.player = player; pickup.inventory = inventory; pickup.audio = audio;
            if (audio != null && audio.AudioData != null)
                audio.PlayWorldSfx(audio.AudioData.MonsterDropSfx, origin);
            Vector2 direction = Random.insideUnitCircle.normalized;
            pickup.velocity = new Vector3(direction.x * settings.launchOutSpeed, settings.launchUpSpeed, direction.y * settings.launchOutSpeed);
            pickup.groundY = origin.y - 0.6f;
            float closest = float.MaxValue;
            var start = origin + Vector3.up * 2;
            int hits = Physics.RaycastNonAlloc(start, Vector3.down, floorHits, 100, groundLayers, QueryTriggerInteraction.Ignore);
            var results = hits == floorHits.Length
                ? Physics.RaycastAll(start, Vector3.down, 100, groundLayers, QueryTriggerInteraction.Ignore) : floorHits;
            for (int i = 0; i < (results == floorHits ? hits : results.Length); i++)
            {
                var hit = results[i];
                if (hit.normal.y < 0.5f || hit.collider.GetComponentInParent<CharacterHealth>() != null || hit.distance >= closest) continue;
                closest = hit.distance; pickup.groundY = hit.point.y;
            }
            if (!pickup.image) pickup.CreateIcon();
            pickup.icon = drop.icon != null ? drop.icon : drop.item.InventoryIcon;
            pickup.image.sprite = pickup.icon;
            pickup.image.color = pickup.icon ? Color.white : drop.item.FallbackColor;
            pickup.gameObject.SetActive(true);
            return pickup;
        }

        private void CreateIcon()
        {
            name = "Monster Drop";
            var canvasObject = new GameObject("Icon", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvasObject.transform;
            rect.sizeDelta = new Vector2(100, 100);
            rect.localScale = Vector3.one * .01f;
            var iconObject = new GameObject("Item Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            iconObject.transform.SetParent(canvasObject.transform, false);
            image = iconObject.GetComponent<UnityEngine.UI.Image>();
            image.preserveAspect = true; image.raycastTarget = false;
            var iconRect = (RectTransform)iconObject.transform;
            iconRect.anchorMin = Vector2.zero; iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = iconRect.offsetMax = Vector2.zero;
        }
        private void LateUpdate()
        {
            if(WorldActorVisibility.ShouldPause(this))return;
            if (view == null) view = Camera.main;
            if (view != null) transform.rotation = view.transform.rotation;
        }
        public void ResumeVisibilityTimers(float seconds){landedTime+=seconds;}
        private void Update()
        {
            StackIcons();
            if (!isActiveAndEnabled) return;
            if(WorldActorVisibility.ShouldPause(this))return;
            if (settings == null) return;
            float floor = groundY + Mathf.Max(0.01f, settings.iconSize) * 0.5f;
            if (!landed)
            {
                velocity += Physics.gravity * Time.deltaTime;
                Vector3 step = velocity * Time.deltaTime;
                float distance = step.magnitude;
                if (distance > 0 && Physics.SphereCast(transform.position, 0.05f, step / distance, out var hit, distance,
                    ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<CharacterHealth>() == null)
                {
                    transform.position = hit.point + hit.normal * 0.06f;
                    if (hit.normal.y > 0.5f) Land();
                    else velocity = Vector3.Reflect(velocity, hit.normal) * 0.4f;
                }
                else transform.position += step;
                if (transform.position.y <= floor)
                {
                    transform.position = new Vector3(transform.position.x, floor, transform.position.z);
                    Land();
                }
                return;
            }
            if (Time.time - landedTime < settings.groundWaitSeconds || player == null || player.Health <= 0 || inventory == null) return;
            Vector3 target = player.transform.position + Vector3.up * 0.8f;
            if ((target - transform.position).sqrMagnitude > settings.attractionRadius * settings.attractionRadius) return;
            if (!inventory.CanAddItem(item)) return;
            pulling = true;
            pullSpeed += Mathf.Max(0, settings.attractionAcceleration) * Time.deltaTime;
            transform.position = Vector3.MoveTowards(transform.position, target, pullSpeed * Time.deltaTime);
            if ((target - transform.position).sqrMagnitude >= 0.15f * 0.15f) return;
            int take = Mathf.Min(amount, inventory.GetAvailableSpace(item));
            if (take > 0 && inventory.TryAddItem(item, take))
            {
                if (audio != null && audio.AudioData != null)
                    audio.PlayWorldSfx(audio.AudioData.MonsterLootSfx, transform.position);
                amount -= take;
                if (amount > 0) { pulling = false; return; }
                Recycle();
            }
        }
        private void Land()
        {
            if (landed) return;
            landed = true; landedTime = Time.time;
            pullSpeed = Mathf.Max(0.1f, settings.attractionSpeed);
        }
    }
}
