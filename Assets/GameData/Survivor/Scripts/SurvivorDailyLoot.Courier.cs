using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    public enum Shipment : byte { Available, Reserved, Delivered }

    public sealed partial class SurvivorDailyLoot
    {
        private enum Flight { Wander, Acknowledge, Fetch, Lift, Return, Release }
        private struct Cargo
        {
            public SurvivorLootBox map;
            public XPGemManager.FreeChest drop;
            public int index;
            public bool Exists => map || drop != null;
            public Vector3 Point => map ? map.transform.position : drop.State.position - Vector3.up * XPGemManager.ChestHover;
        }

        private readonly Cargo[] order = new Cargo[5];
        private Transform kite, leftArm, rightArm, parcel;
        private MeshFilter face;
        private Mesh neutralBody, happyBody;
        private Camera replyCamera;
        private MiningAudioManager courierAudio;
        private const float ReplyDuration = 1.55f;
        internal bool CourierReplying => flight == Flight.Acknowledge && kite;
        private TerrainGenerator island;
        private NativeHordeRuntime horde;
        private XPGemManager pickups;
        private Flight flight;
        private Cargo cargo;
        private Vector3 destination, parcelOffset;
        private float timer, nextRoam, nextSetup, returnSpeed;
        private Vector3 lastPlayer;
        private System.Func<int, bool> receiveDrop;
        private const float CruiseSpeed = 8f;

        private void ResetCourier()
        {
            CloseCourierOffer();
            ClearPhones();
            if (kite) Destroy(kite.gameObject);
            if (parcel) Destroy(parcel.gameObject);
            kite = parcel = null;
            flight = Flight.Wander;
            cargo = default;
            nextSetup = 0;
            System.Array.Clear(order, 0, order.Length);
        }
        // Keep the original quote for this run. The old float comparison rejected
        // valid orders on Mono (e.g. 15.53f + 5f vs a stored float at checkout).
        private int offerCount => progress.courierOrderSize;
        private float offerCost => progress.courierUnitCents * (long)offerCount / 100f;
        private bool HasCourierQuote => offerCount > 0 && offerCount <= order.Length &&
            progress.courierUnitCents >= 500;

        private void EnsureCourierQuote(int available)
        {
            if (HasCourierQuote || available <= 0) return;
            progress.courierOrderSize = Random.Range(1, Mathf.Min(available, order.Length) + 1);
            progress.courierUnitCents = Mathf.RoundToInt(NextGoldPrice * 100f) + 500;
            Save();
        }
        internal Transform CourierAnchor => kite;

        private static float Horizontal(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return (a - b).sqrMagnitude;
        }

        internal bool CanTalkToCourier => kite && flight == Flight.Wander && progress.courierCooldown <= 0f &&
            RewardPlayer && Horizontal(kite.position, RewardPlayer.transform.position) <= 9f &&
            Mathf.Abs(kite.position.y - RewardPlayer.transform.position.y) < 3f &&
            cards.CanCollect && !saveBlocked && !RunCheckpoint.IsRestoring && HasSupportChestReward &&
            AvailableCount(1) != 0;

        private bool CanShipBox(int i)
        {
            var box = boxes[i];
            return i < progress.boxes.Count && !progress.boxes[i].collected &&
                progress.boxes[i].shipment == Shipment.Available &&
                box && box.Shipping == Shipment.Available && box.ReadyToOpen;
        }

        private static bool CanShipDrop(XPGemManager.FreeChest drop) =>
            !drop.InFlight && drop.State.shipment == Shipment.Available &&
            drop.Visual && drop.Visual.activeInHierarchy;

        private Cargo FindCargo(Shipment status, Vector3 from)
        {
            Cargo result = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < boxes.Count; i++)
            {
                var box = boxes[i];
                if (!box || box.Shipping != status || box.ChestOpened ||
                    (status == Shipment.Available && !CanShipBox(i))) continue;
                float distance = Horizontal(from, box.transform.position);
                if (distance >= best) continue;
                best = distance;
                result = new Cargo { map = box, index = i };
            }
            var drops = pickups.CourierChests;
            for (int i = 0; i < drops.Count; i++)
            {
                var drop = drops[i];
                if (drop.State.shipment != status || (status == Shipment.Available && !CanShipDrop(drop))) continue;
                float distance = Horizontal(from, drop.State.position);
                if (distance >= best) continue;
                best = distance;
                result = new Cargo { drop = drop };
            }
            return result;
        }

        private int AvailableCount(int limit)
        {
            int count = 0;
            for (int i = 0; i < boxes.Count && count < limit; i++)
                if (CanShipBox(i)) count++;
            // Keep the offer within the remaining map count. Elite drops can still be picked first.
            if (count >= limit || (count != 0 && !HasCourierQuote)) return count;
            // A fixed order may need the remaining map chests plus eligible elite drops.
            var drops = pickups.CourierChests;
            for (int i = 0; i < drops.Count && count < limit; i++)
                if (CanShipDrop(drops[i])) count++;
            return count;
        }

        private void MarkShipment(Cargo item, Shipment status)
        {
            if (item.map)
                item.map.Shipping = progress.boxes[item.index].shipment = status;
            else item.drop.State.shipment = status;
        }

        private bool BuyDelivery()
        {
            if (!kite || flight != Flight.Wander || !wallet ||
                (progress.courierCooldown > 0 && phoneState != PhoneState.Connected) ||
                !HasCourierQuote || offerCount > AvailableCount(offerCount) || GameSave.SuppressWrites ||
                !GameSave.Store.Writable || saveBlocked || RunCheckpoint.IsRestoring || !HasSupportChestReward ||
                wallet.CurrentMoney < offerCost) return false;

            // Reserve the complete route before debiting. Both chest stores persist the same state.
            Vector3 from = kite.position;
            for (int i = 0; i < offerCount; i++)
            {
                order[i] = FindCargo(Shipment.Available, from);
                if (!order[i].Exists)
                {
                    for (int j = 0; j < i; j++) MarkShipment(order[j], Shipment.Available);
                    return false;
                }
                MarkShipment(order[i], Shipment.Reserved);
                from = RewardPlayer.transform.position;
            }
            if (!wallet.TrySpend(offerCost))
            {
                for (int i = 0; i < offerCount; i++) MarkShipment(order[i], Shipment.Available);
                return false;
            }
            cargo = order[0];
            timer = 0f;
            replyCamera = Camera.main;
            if (happyBody) face.sharedMesh = happyBody;
            flight = Flight.Acknowledge;
            Save();
            GameSaveHost.RequestCheckpoint();
            return true;
        }

        private float FloorAt(Vector3 point)
        {
            if (!horde) horde = NativeHordeRuntime.ActiveRun;
            if (horde && horde.PickupTerrain.groundHeights.IsCreated)
            {
                float height = horde.RocketGround(point);
                if (float.IsFinite(height)) return height;
            }
            return island.TrySample(point, out var surface, out _) ? surface.y : point.y;
        }

        private Vector3 Waypoint(Vector3 origin, float radius)
        {
            float angle = Random.Range(0f, 2f * Mathf.PI);
            var min = island.PlayableMinXZ;
            var max = island.PlayableMaxXZ;
            for (int i = 0; i < 32; i++, angle += 2.399963f)
            {
                var p = origin + radius * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                if (p.x < min.x || p.x > max.x || p.z < min.y || p.z > max.y ||
                    !island.IsOnConnectedGround(p)) continue;
                p.y = FloorAt(p);
                return p;
            }
            return origin;
        }

        private void StartCourier(Vector3 player)
        {
            nextSetup = Time.time + 1f;
            flightLayers = LayerMask.GetMask("Ground", "Terrain", "Wall", "MapObstacle");
            island = FindAnyObjectByType<TerrainGenerator>();
            if (!island || !island.HasLayout || !data || !wallet || progress.day < 0) return;
            horde = FindAnyObjectByType<NativeHordeRuntime>();
            var point = Waypoint(player, 20f);
            if (Horizontal(point, player) < 399f) return;
            var prefab = Resources.Load<GameObject>("KiteCourier/Kite");
            if (!prefab) return;
            var model = SurvivorChestVisual.CreateDroppedModel(data.prefab, Color.white);
            if (!model) return;
            pickups = XPGemManager.For(RewardPlayer);
            courierAudio = FindAnyObjectByType<MiningAudioManager>();
            receiveDrop = TryPrepareFreeSupportReward;
            kite = Instantiate(prefab, point + Vector3.up * .75f, Quaternion.identity, transform).transform;
            if (CoopRoom.Playing) kite.gameObject.AddComponent<LocalCourier>();
            kite.localScale = Vector3.one * .78f;
            face = kite.Find("Body").GetComponent<MeshFilter>();
            neutralBody = face.sharedMesh;
            happyBody = Resources.Load<Mesh>("KiteCourier/Happy");
            leftArm = kite.Find("Left");
            rightArm = kite.Find("Right");
            parcel = model.transform;
            parcelOffset = parcel.localPosition;
            parcel.SetParent(transform, true);
            model.SetActive(false);
            destination = point;
            nextRoam = Time.time + 1.5f;
            cargo = FindCargo(Shipment.Reserved, point);
            flight = cargo.Exists ? Flight.Fetch : Flight.Wander;
        }

        private const float HullRadius = .65f;
        private static readonly Vector3 HullExtents = new(HullRadius, .5f, HullRadius);
        private int flightLayers;

        private bool Fly(Vector3 goal, float speed, float altitude)
        {
            var pos = kite.position;
            goal.y = pos.y;
            var delta = goal - pos;
            float dt = Time.deltaTime;
            if (delta.sqrMagnitude > .04f)
                kite.rotation = Quaternion.RotateTowards(kite.rotation, Quaternion.LookRotation(-delta), 380f * dt);
            float step = Mathf.Min(speed * dt, delta.magnitude);
            Vector3 next = HordeDataWorld.FlightStep(pos, delta, step);
            float floor = FloorAt(next);
            float targetY = floor + altitude;
            if (step > 0f)
            {
                var heading = delta.normalized;
                float ahead = Mathf.Min(delta.magnitude, step + HullRadius);
                float ledge = FloorAt(pos + heading * ahead);
                // Sweep the hull, including on a long frame. Flat ground is below the sweep.
                Vector3 center = pos + Vector3.up * HullExtents.y;
                bool blocked = ledge > pos.y + .2f ||
                    Physics.BoxCast(center, HullExtents, heading, Quaternion.identity, step + .06f, flightLayers, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    if (flight == Flight.Wander)
                    {
                        destination = pos;
                        nextRoam = Time.time + .15f;
                        return false;
                    }
                    // Paid trips climb in front of a cliff before crossing it.
                    next = pos;
                    targetY = Mathf.Max(ledge + altitude, pos.y + 1f);
                }
                else if (flight == Flight.Return || flight == Flight.Fetch)
                {
                    float preview = FloorAt(pos + heading * Mathf.Min(delta.magnitude, step + speed * .3f));
                    targetY = Mathf.Max(targetY, Mathf.Max(ledge + altitude, preview + altitude - .3f));
                }
            }
            // A thin wall may be narrower than one terrain cell. Keep the hull above
            // its top until the trailing edge clears, even when the far side drops away.
            if (pos.y > targetY + .1f && step > 0f &&
                Physics.BoxCast(next + Vector3.up * (HullExtents.y + .1f), HullExtents,
                    Vector3.down, out var hit, Quaternion.identity, pos.y - targetY + .1f, flightLayers, QueryTriggerInteraction.Ignore))
                targetY = Mathf.Max(targetY, pos.y + .1f - hit.distance);
            next.y = Mathf.MoveTowards(pos.y, targetY, 12f * dt);
            pos = next;
            kite.position = pos;
            return Horizontal(pos, goal) < .01f && Mathf.Abs(pos.y - floor - altitude) < .07f;
        }

        private void SetGrip(float open)
        {
            leftArm.localRotation = Quaternion.Euler(0, 0, -open * 25f);
            rightArm.localRotation = Quaternion.Euler(0, 0, open * 25f);
        }

        private void FaceViewer(Camera viewer, float dt)
        {
            if (!viewer) return;
            // The visor faces local -Z. Tip it up towards the gameplay camera.
            Vector3 away = kite.position - viewer.transform.position;
            if (away.sqrMagnitude > .01f)
                kite.rotation = Quaternion.RotateTowards(kite.rotation, Quaternion.LookRotation(away), 640f * dt);
        }

        private void TickCourier()
        {
            if (!RewardPlayer || RunCheckpoint.IsRestoring) return;
            Vector3 player = RewardPlayer.transform.position;
            if (!kite)
            {
                if (Time.time >= nextSetup) StartCourier(player);
                return;
            }
            float dt = Time.deltaTime;
            float hover = .76f + Mathf.Sin(Time.time * 3.6f) * .075f;
            switch (flight)
            {
                case Flight.Wander:
                    progress.courierCooldown = Mathf.Max(0, progress.courierCooldown - dt);
                    if (Time.time >= nextRoam)
                    {
                        destination = Waypoint(kite.position, Random.Range(9f, 26f));
                        nextRoam = Time.time + Random.Range(6f, 10f);
                    }
                    bool stop = Horizontal(kite.position, player) <= 9f && progress.courierCooldown <= 0;
                    Fly(stop ? kite.position : destination, 3.4f, hover);
                    if (stop)
                    {
                        if (!replyCamera || !replyCamera.isActiveAndEnabled) replyCamera = Camera.main;
                        FaceViewer(replyCamera, dt);
                    }
                    break;
                case Flight.Acknowledge:
                    timer += dt;
                    FaceViewer(replyCamera, dt);
                    float hop = Mathf.Sin(Mathf.PI * Mathf.Clamp01(timer / .58f));
                    Fly(kite.position, 0, hover + .20f * hop * hop);
                    SetGrip(.48f * hop);
                    if (timer >= ReplyDuration)
                    {
                        face.sharedMesh = neutralBody;
                        SetGrip(0);
                        flight = Flight.Fetch;
                    }
                    break;
                case Flight.Fetch:
                    float distance = Horizontal(kite.position, cargo.Point);
                    SetGrip(Mathf.Clamp01(1f - distance / 9f));
                    if (!Fly(cargo.Point, 18f, Mathf.Min(hover, distance * .15f))) break;
                    timer = 0;
                    flight = Flight.Lift;
                    break;
                case Flight.Lift:
                    timer += dt;
                    SetGrip(1f - Mathf.SmoothStep(0f, 1f, timer / .24f));
                    if (timer < .24f) break;
                    if (cargo.map) cargo.map.gameObject.SetActive(false);
                    else
                    {
                        cargo.drop.InFlight = true;
                        if (cargo.drop.Visual) cargo.drop.Visual.SetActive(false);
                    }
                    parcel.gameObject.SetActive(true);
                    timer = 0;
                    returnSpeed = 0;
                    lastPlayer = player;
                    flight = Flight.Return;
                    if (courierAudio) courierAudio.PlayKiteLift();
                    break;
                case Flight.Return:
                    float remaining = Mathf.Sqrt(Horizontal(kite.position, player));
                    float pace = Mathf.Sqrt(Horizontal(player, lastPlayer)) / Mathf.Max(dt, .0001f);
                    lastPlayer = player;
                    // Accelerate gently, braking relative to a moving recipient.
                    float cruise = Mathf.Max(CruiseSpeed, pace + 2f);
                    float goalSpeed = Mathf.Min(cruise, pace + Mathf.Sqrt(20f * remaining));
                    returnSpeed = Mathf.MoveTowards(returnSpeed, Mathf.Min(24f, goalSpeed), 12f * dt);
                    float rise = Mathf.SmoothStep(0, 1, timer / .65f);
                    timer += dt;
                    if (!Fly(player, returnSpeed, (hover + .5f) * rise) || rise < 1) break;
                    timer = 0;
                    flight = Flight.Release;
                    break;
                case Flight.Release:
                    timer += dt;
                    float t = Mathf.Clamp01(timer / .42f);
                    float height = FloorAt(player);
                    kite.position = new Vector3(player.x, height + 1.25f + .25f * Mathf.SmoothStep(0, 1, t), player.z);
                    SetGrip(Mathf.SmoothStep(0f, 1f, t * 3f));
                    parcel.position = new Vector3(player.x, height + 1.25f * (1f - t*t), player.z) + kite.rotation * parcelOffset;
                    if (t >= 1f) Deliver(new Vector3(player.x, height, player.z));
                    break;
            }
            if (flight == Flight.Return)
                parcel.SetPositionAndRotation(kite.position + kite.rotation * parcelOffset, kite.rotation);
        }

        private void Deliver(Vector3 point)
        {
            parcel.gameObject.SetActive(false);
            MarkShipment(cargo, Shipment.Delivered);
            if (cargo.map)
            {
                cargo.map.transform.SetPositionAndRotation(point, kite.rotation);
                cargo.map.gameObject.SetActive(true);
                progress.boxes[cargo.index].runtime = cargo.map.CaptureRuntime();
            }
            else
            {
                var drop = cargo.drop;
                var offset = point - cargo.Point;
                drop.State.position += offset;
                drop.State.groundY = drop.State.position.y;
                drop.InFlight = false;
                if (drop.Visual)
                {
                    drop.Visual.transform.position += offset;
                    drop.Visual.SetActive(true);
                }
            }
            if (courierAudio) courierAudio.PlayKiteLanding();
            Cargo arrived = cargo;
            SetGrip(0);
            cargo = FindCargo(Shipment.Reserved, point);
            flight = cargo.Exists ? Flight.Fetch : Flight.Wander;
            if (!cargo.Exists)
            {
                progress.courierCooldown = CourierRestSeconds;
                nextRoam = 0f;
            }

            // The ordinary roll owns the reward and the pause until the player accepts or banishes it.
            progress.courierReward = true;
            bool opened = arrived.map ? TryPurchase(arrived.map, true, out _) :
                pickups.DeliverFreeChest(arrived.drop, receiveDrop);
            if (!opened) progress.courierReward = false;
        }
    }
}
