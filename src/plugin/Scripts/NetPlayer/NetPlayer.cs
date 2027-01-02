using Assets.Scripts.Camera;
using Assets.Scripts.Game.Combat.ConstantAttacks;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Extensions;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Snapshot;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace TeamBonk.Scripts.NetPlayer
{
    public class NetPlayer : MonoBehaviour
    {
        public GameObject Model { get; set; }
        private PlayerRenderer playerRenderer => Model.GetComponent<PlayerRenderer>();
        private Animator Animator => Model.GetComponent<Animator>();
        private PlayerInventory inventory { get; set; }

        public Rigidbody Rigidbody { get; internal set; }

        private Dictionary<EWeapon, ConstantAttack> constantAttacks = [];

        private uint connectionId { get; set; }
        public uint ConnectionId => connectionId;

        public PlayerInventory Inventory => inventory;

        private PlayerInterpolator interpolator;

        public StealWeaponWui StealWeaponWui { get; internal set; }
        public ReturnWeaponWui ReturnWeaponWui { get; internal set; }

        private IPlayerManagerService playerManagerService;
        private ISynchronizationService synchronizationService;
        private bool hasInitializedConstantAttacks = false;

        private GameObject minimapIcon;
        private GameObject nameplate;
        private TextMeshProUGUI nameplateText;
        private GraveMarker graveMarker;
        private bool isDead;
        private float nextTickErrorAt;
        private const float NAMEPLATE_MAX_DISTANCE = 100f;
        private const float NAMEPLATE_Y_OFFSET = 5.0f;
        private const float NAMEPLATE_Y_OFFSET_GRAVE = 9.0f; // above the tombstone and whoever stands there

        protected void Awake()
        {
            interpolator = gameObject.AddComponent<PlayerInterpolator>();
            playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
            synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        }

        protected void Update()
        {
            if (Model == null) return;

            UpdateNameplateRotation();

            if (isDead)
            {
                return;
            }

            if (!hasInitializedConstantAttacks && GameManager.Instance != null && GameManager.Instance.player != null && GameManager.Instance.player.inventory != null)
            {
                RefreshConstantAttack(new());
                hasInitializedConstantAttacks = true;
            }

            if (constantAttacks.Count == 0)
            {
                return;
            }

            var body = Model.transform;
            var position = body.position;
            var rotation = body.rotation;
            var up = rotation * Vector3.up;
            var upright = Quaternion.FromToRotation(Vector3.up, up);
            foreach (var constantAttack in constantAttacks.Values) //Needed as the ConstantAttacks to update
            {
                if (constantAttack == null)
                {
                    continue; // one that is gone must not stop the others
                }

                constantAttack.transform.SetPositionAndRotation(position, constantAttack is ProjectileDragonsBreath
                    ? rotation
                    : Quaternion.AngleAxis(MyTime.time * 20f * constantAttack.GetAuraRotationSpeed(), up) * upright);
            }


        }

        public void FixedUpdate()
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null || GameManager.Instance.player.inventory == null)
            {
                return;
            }

            if (inventory == null)
            {
                return;
            }

            if (isDead)
            {
                return;
            }


            var isHost = synchronizationService.IsServerMode() ?? false;

            if (!isHost)
            {
                inventory.statusEffects.Tick();
                return;
            }

            // P1-11: the pop must be in finally, or position reads stay redirected.
            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            // One event for all inventories: this player's stat panel, pickup range and spawner would take a teammate's numbers from it.
            // What a teammate's own things need of it arrives over the network (OnRemoteStatsChanged).
            var listeners = PlayerStatsNew.A_StatUpdate;
            PlayerStatsNew.A_StatUpdate = null;
            try
            {
                inventory.PhysicsTick();
            }
            catch (System.Exception ex)
            {
                if (Time.unscaledTime >= nextTickErrorAt) // it comes back 50 times a second
                {
                    nextTickErrorAt = Time.unscaledTime + 10f;
                    Plugin.Log.LogError($"Error in Inventory.PhysicsTick: {ex}");
                }
            }
            finally
            {
                var added = PlayerStatsNew.A_StatUpdate; // by something that was just created
                PlayerStatsNew.A_StatUpdate = added == null ? listeners
                    : Il2CppSystem.Delegate.Combine(listeners, added).Cast<Il2CppSystem.Action<Assets.Scripts.Menu.Shop.EStat>>();
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }

        private Quaternion GetRotation(PlayerUpdate update)
        {
            var axisInput = Quantizer.Dequantize(update.MovementState.AxisInput);
            if (axisInput.sqrMagnitude > 0.1f)
            {
                var camForward = Quantizer.Dequantize(update.MovementState.CameraForward);
                var camRight = Quantizer.Dequantize(update.MovementState.CameraRight);

                camForward.y = 0;
                camRight.y = 0;
                camForward.Normalize();
                camRight.Normalize();

                var moveDir = (camForward * axisInput.y + camRight * axisInput.x).normalized;

                // Avoids LookRotation's zero-vector log spam (vertical camera).
                if (moveDir == Vector3.zero)
                {
                    return Quaternion.identity;
                }

                return Quaternion.LookRotation(moveDir);
            }

            return Quaternion.identity;
        }

        public void AddUpdate(PlayerUpdate update)
        {
            var snapshot = new PlayerSnapshot
            {
                Timestamp = Time.timeAsDouble,
                Position = update.Position.ToUnityVector3(),
                Rotation = GetRotation(update),
                AnimatorState = update.AnimatorState,
            };

            interpolator.AddSnapshot(snapshot);
        }


        /// <summary>The character on screen; lets a late <c>SelectedCharacter</c> be noticed.</summary>
        public ECharacter BuiltAs { get; private set; }

        public string BuiltWithSkin { get; private set; } = "";

        public uint BuiltWithHat { get; set; }

        public void Initialize(ECharacter eCharacter, uint connectionId, string skin)
        {
            BuiltAs = eCharacter;
            BuiltWithSkin = skin ?? "";

            Plugin.Log.LogInfo($"Initializing NetPlayer for character {eCharacter} with ConnectionId {connectionId} and skin {skin}");
            this.connectionId = connectionId;

            var characterData = OtherMods.Character(eCharacter);
            this.Model = GameObject.Instantiate(characterData.prefab);
            this.Model.name = $"NetPlayer_{connectionId}_{eCharacter}";
            inventory = playerManagerService.FindPlayerInventory(connectionId);

            if (inventory == null)
            {
                // finally: a throw would leave the game statics silenced (cf. P0-6).
                Plugin.Instance.SavePlayerInventoryActions();
                try
                {
                    // In a run that has begun, their first weapon would be announced as one of this player's.
                    using (Plugin.SuppressOutbound())
                    {
                        inventory = new PlayerInventory(characterData);
                    }
                }
                finally
                {
                    Plugin.Instance.RestorePlayerInventoryActions();
                }

                playerManagerService.AddPlayerInventory(connectionId, inventory);
            }

            this.Model.transform.position = GameManager.Instance.player.GetFeetPosition() + new Vector3(2, 0, 0);

            var spawnDir = GameManager.Instance.player.spawnDir;
            this.Model.transform.rotation = spawnDir == Vector3.zero
                ? Quaternion.identity
                : Quaternion.LookRotation(spawnDir, Vector3.up);

            var playerRenderer = Model.AddComponent<PlayerRenderer>();
            playerRenderer.SetCharacter(characterData, inventory, Vector3.zero);

            var currentSkin = Skins.Find(eCharacter, skin);
            if (currentSkin != null)
            {
                playerRenderer.SetSkin(currentSkin);
                var smr = Model.GetComponentInChildren<SkinnedMeshRenderer>();
                Il2CppFindHelper.RuntimeSetSharedMaterials(smr, playerRenderer.activeMaterials);
            }

            playerRenderer.rendererObject.SetActive(false);

            if (Rigidbody == null) // there already when a player's looks have changed
            {
                Rigidbody = this.gameObject.AddComponent<Rigidbody>();
            }

            var playerRigidbody = GameManager.Instance.player.GetComponent<Rigidbody>();
            Rigidbody.mass = playerRigidbody.mass;
            Rigidbody.drag = playerRigidbody.drag;
            Rigidbody.angularDrag = playerRigidbody.angularDrag;
            Rigidbody.useGravity = playerRigidbody.useGravity;
            Rigidbody.isKinematic = playerRigidbody.isKinematic;
            Rigidbody.interpolation = playerRigidbody.interpolation;
            Rigidbody.collisionDetectionMode = playerRigidbody.collisionDetectionMode;
            Rigidbody.constraints = playerRigidbody.constraints;
            Rigidbody.gameObject.layer = playerRigidbody.gameObject.layer;

            Rigidbody.transform.position = this.Model.transform.position;

            interpolator.Initialize(this.Model.transform, this.Animator, this.Model.GetComponent<HoverAnimations>());

            CreateMinimapIcon();
            CreateNameplate();
        }

        /// <summary>Nothing may escape: exceptions crossing the IL2CPP trampoline are logged anonymously.</summary>
        private void OnDestroy()
        {
            try
            {
                Destroy();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[netplayer] Teardown of {connectionId} threw and was contained: {ex.Message}");
            }
        }

        internal void Destroy()
        {
            if (minimapIcon != null)
            {
                GameObject.Destroy(minimapIcon);
            }

            if (nameplate != null)
            {
                GameObject.Destroy(nameplate);
            }

            if (nameplateText != null)
            {
                GameObject.Destroy(nameplateText);
            }

            graveMarker?.Remove();
            hasInitializedConstantAttacks = false; // the interpolator stays: it goes on with the next look

            if (constantAttacks != null)
            {
                foreach (var constantAttack in constantAttacks.Values)
                {
                    if (constantAttack != null)
                    {
                        GameObject.Destroy(constantAttack.gameObject);
                    }
                }

                constantAttacks.Clear();
            }

            if (StealWeaponWui != null)
            {
                GameObject.Destroy(StealWeaponWui.gameObject);
            }

            if (ReturnWeaponWui != null)
            {
                GameObject.Destroy(ReturnWeaponWui.gameObject);
            }

            // Not while the inventory is kept for reuse: ItemInventory.Cleanup (decompiled 0x180442570)
            // unsubscribes every item's static listeners. Disconnect and session reset clean it up instead.
            if (inventory != null && playerManagerService?.IsKeptInventory(connectionId, inventory) != true)
            {
                inventory.Cleanup();
            }

            if (this.Model != null)
            {
                GameObject.Destroy(this.Model);
            }
        }

        private bool DoesWeaponNeedConstantAttack(WeaponData weaponData)
        {
            var eWeapon = OtherMods.KindOf(weaponData);

            switch (eWeapon)
            {
                case EWeapon.Aura:
                case EWeapon.Aegis:
                case EWeapon.Chunkers:
                case EWeapon.DragonsBreath:
                case EWeapon.Frostwalker:
                case EWeapon.SpaceNoodle:
                    return true;
                default:
                    return false;
            }
        }

        internal void RefreshLook()
        {
            foreach (var attack in constantAttacks.Values)
            {
                if (attack == null)
                {
                    continue;
                }

                if (Configuration.ModConfig.FadeTeammateAttacks.Value)
                {
                    TeammateLook.Apply(attack.gameObject, connectionId);
                }
                else
                {
                    TeammateLook.Clear(attack.gameObject);
                }
            }
        }

        /// <summary>OB-1: replays stats into constant attacks, as A_StatUpdate does locally (ChunkersAttack.OnStatUpdate, VA 0x180352590).</summary>
        public void OnRemoteStatsChanged(System.Collections.Generic.List<int> changedStats)
        {
            if (constantAttacks == null || constantAttacks.Count == 0)
            {
                return;
            }

            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            try
            {
                foreach (var constantAttack in constantAttacks.Values)
                {
                    if (constantAttack == null)
                    {
                        continue;
                    }

                    foreach (var stat in changedStats)
                    {
                        try
                        {
                            constantAttack.OnStatUpdate((Assets.Scripts.Menu.Shop.EStat)stat);
                        }
                        catch (System.Exception ex)
                        {
                            Plugin.Log.LogWarning(
                                $"[netplayer] {connectionId}: OnStatUpdate({stat}) on {constantAttack.name} threw: {ex.Message}");
                        }
                    }

                    TeammateLook.Apply(constantAttack.gameObject, connectionId); // it may have grown another shield
                }
            }
            finally
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }

        public void RefreshConstantAttack(Il2CppSystem.Collections.Generic.List<StatModifier> upgradeModifiers)
        {
            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            try
            {

                foreach (var weaponKey in inventory.weaponInventory.weapons.Keys)
                {
                    var weapon = inventory.weaponInventory.weapons[weaponKey];

                    if (!DoesWeaponNeedConstantAttack(weapon.weaponData))
                    {
                        continue;
                    }

                    if (constantAttacks.TryGetValue(weapon.weaponData.eWeapon, out var running) && running != null)
                    {
                        foreach (var upgrade in upgradeModifiers)
                        {
                            running.OnStatUpdate(upgrade.stat);
                        }
                        continue;
                    }

                    constantAttacks.Remove(weapon.weaponData.eWeapon); // destroyed: it is made again below

                    var attack = GameObject.Instantiate(weapon.weaponData.attack);

                    switch (OtherMods.KindOf(weapon.weaponData))
                    {
                        case EWeapon.Aura:
                            var constantAttack = attack.GetComponent<CombatAura>();
                            constantAttack.Set(weapon);
                            constantAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, constantAttack);
                            DynamicData.For(constantAttack).Set("ownerId", connectionId);
                            break;
                        case EWeapon.Aegis:
                            var aegisAttack = attack.GetComponent<AegisAttack>();
                            aegisAttack.Set(weapon);
                            aegisAttack.currentAmount = 2;
                            aegisAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, aegisAttack);
                            DynamicData.For(aegisAttack).Set("ownerId", connectionId);
                            break;
                        case EWeapon.Chunkers:
                            var chunkersAttack = attack.GetComponent<ChunkersAttack>();
                            chunkersAttack.Set(weapon);
                            chunkersAttack.currentAmount = 2;
                            chunkersAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, chunkersAttack);
                            DynamicData.For(chunkersAttack).Set("ownerId", connectionId);
                            break;
                        case EWeapon.DragonsBreath:
                            var dragonBreathAttack = attack.GetComponent<ProjectileDragonsBreath>();
                            dragonBreathAttack.Set(weapon);
                            dragonBreathAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, dragonBreathAttack);
                            DynamicData.For(dragonBreathAttack).Set("ownerId", connectionId);
                            break;
                        case EWeapon.Frostwalker:
                            var frostwalkerAttack = attack.GetComponent<IceAura>();
                            frostwalkerAttack.Set(weapon);
                            frostwalkerAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, frostwalkerAttack);
                            DynamicData.For(frostwalkerAttack).Set("ownerId", connectionId);
                            break;
                        case EWeapon.SpaceNoodle:
                            var laserBeamAttack = attack.GetComponent<LaserBeamAttack>();
                            laserBeamAttack.Set(weapon);
                            laserBeamAttack.transform.SetParent(this.Model.transform);
                            constantAttacks.Add(weapon.weaponData.eWeapon, laserBeamAttack);
                            DynamicData.For(laserBeamAttack).Set("ownerId", connectionId);
                            break;
                        default:
                            Plugin.Log.LogWarning($"Unhandled constant attack for weapon {weapon.weaponData.eWeapon}");
                            break;
                    }

                    TeammateLook.Apply(attack.gameObject, connectionId);
                    if (isDead)
                    {
                        attack.SetActive(false); // until they are back
                    }
                }
            }
            finally
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }

        private void CreateMinimapIcon()
        {
            try
            {
                var minimapCamera = GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
                if (minimapCamera == null || minimapCamera.playerIcon == null)
                {
                    Plugin.Log.LogWarning("Cannot create minimap icon: playerIcon is null");
                    return;
                }

                var playerIcon = minimapCamera.playerIcon;

                minimapIcon = GameObject.Instantiate(playerIcon.gameObject);
                minimapIcon.name = $"MinimapIcon_NetPlayer_{connectionId}";

                minimapIcon.transform.SetParent(this.Model.transform, false);
                minimapIcon.transform.localPosition = playerIcon.localPosition;
                minimapIcon.transform.localRotation = playerIcon.localRotation;
                minimapIcon.transform.localScale = playerIcon.localScale;

                minimapIcon.layer = playerIcon.gameObject.layer;
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Error creating minimap icon for NetPlayer {connectionId}: {ex}");
            }
        }

        private void CreateNameplate()
        {
            try
            {
                var player = playerManagerService.GetPlayer(connectionId);
                if (player == null)
                {
                    Plugin.Log.LogWarning($"Cannot create nameplate: Player not found for connectionId {connectionId}");
                    return;
                }

                if (UiManager.Instance == null)
                {
                    Plugin.Log.LogWarning("Np UiManager.Instance ?");
                    return;
                }

                nameplate = new GameObject($"Nameplate_NetPlayer_{connectionId}");
                nameplateText = nameplate.AddComponent<TextMeshProUGUI>();

                nameplateText.richText = false; // players choose their names
                nameplateText.text = player.Name;
                nameplateText.fontSize = 24;
                nameplateText.alignment = TextAlignmentOptions.Center;
                nameplateText.color = PlayerColours.Of(connectionId);
                nameplateText.outlineColor = Color.black;
                nameplateText.outlineWidth = 0.2f;
                nameplateText.fontStyle = FontStyles.Bold;

                nameplate.transform.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
                nameplate.transform.SetAsFirstSibling(); // under windows
                nameplateText.raycastTarget = false;
                nameplateText.enableWordWrapping = false;
                nameplateText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                nameplateText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                nameplateText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                nameplateText.rectTransform.sizeDelta = new Vector2(200, 50);
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Error creating nameplate for NetPlayer {connectionId}: {ex}");
            }
        }

        /// <summary>Down players are marked at their coffin.</summary>
        private Vector3 NameplateAnchor()
        {
            var coffin = isDead ? Interactables.InteractableReviver.Of(connectionId) : null;
            return coffin != null ? coffin.transform.position : Model.transform.position;
        }

        private void UpdateNameplateRotation()
        {
            if (nameplate == null || nameplateText == null || Model == null || UiManager.Instance == null
                || GameManager.Instance == null || GameManager.Instance.playerCamera == null || GameManager.Instance.player == null)
            {
                return;
            }

            // Hidden outside play, or it draws over end and loading screens; and over a window it would cover what there is to choose.
            // And two who are down cannot help each other.
            if (!synchronizationService.HasNetplaySessionStarted() || (isDead && Patches.PlayerHealthPatches.IsLocalPlayerDown) || UiManager.Instance.encounterWindows.encounterInProgress || UiManager.Instance.pause.IsPaused())
            {
                nameplate.SetActive(false);
                graveMarker?.Hide();
                return;
            }

            try
            {
                var camera = GameManager.Instance.playerCamera.camera;
                if (camera == null) return;

                var localPlayerPos = GameManager.Instance.player.transform.position;
                var netPlayerPos = NameplateAnchor();

                // A coffin has to be found, so its marker shows from anywhere.
                if (isDead)
                {
                    nameplate.SetActive(false);
                    var player = playerManagerService.GetPlayer(connectionId);
                    if (player != null)
                    {
                        graveMarker ??= new GraveMarker(Skins.Icon((ECharacter)player.Character), player.Name, PlayerColours.Of(connectionId));
                        graveMarker.Show(netPlayerPos + new Vector3(0, NAMEPLATE_Y_OFFSET_GRAVE, 0), localPlayerPos, Interactables.InteractableReviver.Of(connectionId));
                    }

                    return;
                }

                if (PlainMaths.SqrDistance(localPlayerPos, netPlayerPos) > NAMEPLATE_MAX_DISTANCE * NAMEPLATE_MAX_DISTANCE)
                {
                    nameplate.SetActive(false);
                    return;
                }

                var worldPos = netPlayerPos + new Vector3(0, NAMEPLATE_Y_OFFSET, 0);
                var screenPos = camera.WorldToScreenPoint(worldPos);

                if (screenPos.z > 0)
                {
                    nameplateText.rectTransform.position = screenPos;
                    nameplate.SetActive(true);
                }
                else
                {
                    nameplate.SetActive(false);
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Error updating nameplate position: {ex}");
            }
        }

        public void UpdateMinimapIconColor()
        {
            if (minimapIcon == null) return;

            var meshRenderer = minimapIcon.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.material.color = PlayerColours.Of(connectionId); // already a copy of its own
            }
        }

        // FIX P1-9: restore the game static and the position-request queue in finally, or both leak.
        public void AddItem(EItem item)
        {
            var original = ItemInventory.A_ItemAdded;
            ItemInventory.A_ItemAdded = null;

            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            try
            {
                inventory.itemInventory.AddItem(item);
                EffectManager.Instance.OnItemAdded(item);
            }
            finally
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
                ItemInventory.A_ItemAdded = original;
            }

            Plugin.Log.LogDebug($"[items] {connectionId} has {inventory.itemInventory.GetAmount(item)} {item} now.");
            if (item == EItem.Beacon)
            {
                Patches.BeaconPatches.Refresh();
            }
        }

        public void RemoveItem(EItem item)
        {
            var original = ItemInventory.A_ItemRemoved;
            ItemInventory.A_ItemRemoved = null;

            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            try
            {
                inventory.itemInventory.RemoveItem(item, false);
                EffectManager.Instance.OnItemRemoved(item, true);
            }
            finally
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
                ItemInventory.A_ItemRemoved = original;
            }

            Plugin.Log.LogDebug($"[items] {connectionId} lost one {item} and has {inventory.itemInventory.GetAmount(item)} now.");
            if (item == EItem.Beacon)
            {
                Patches.BeaconPatches.Refresh();
            }
        }

        public void ToggleWeapon(EWeapon eWeapon, bool enabled)
        {
            // May arrive before the inventory is filled (final boss arena load); not an error.
            var weapons = Inventory?.weaponInventory?.weapons;
            if (weapons == null || !weapons.ContainsKey(eWeapon))
            {
                Plugin.Log.LogDebug($"[netplayer] {connectionId}: skipped toggling {eWeapon} ({(weapons == null ? "no inventory yet" : "weapon not held")}).");
                return;
            }

            playerManagerService.AddGetNetplayerPositionRequest(connectionId);
            try
            {

                var weapon = weapons[eWeapon];

                // OB-19: A_WeaponToggled is static and would reach the local player's attacks (VA 0x180495340 / 0x1804929E0).
                var originalToggled = Assets.Scripts.Inventory__Items__Pickups.Weapons.WeaponInventory.A_WeaponToggled;
                Assets.Scripts.Inventory__Items__Pickups.Weapons.WeaponInventory.A_WeaponToggled = null;
                try
                {
                    Inventory.weaponInventory.ToggleWeapon(eWeapon, enabled);
                }
                finally
                {
                    Assets.Scripts.Inventory__Items__Pickups.Weapons.WeaponInventory.A_WeaponToggled = originalToggled;
                }

                // Event is silenced, so toggle this avatar's constant attack directly.
                if (constantAttacks.TryGetValue(eWeapon, out var constantAttack) && constantAttack != null)
                {
                    constantAttack.gameObject.SetActive(enabled && !isDead);
                }

                if (!enabled)
                {
                    var fight = MusicController.Instance == null ? null : MusicController.Instance.finalFightController;
                    var boss = fight == null ? null : fight.boss;
                    if (boss == null)
                    {
                        return; // only the animation needs it
                    }

                    var bossTransform = boss.transform;
                    var bossCenter = boss.GetCenterPosition();
                    var bossPosition = boss.transform.position;
                    var direction = bossCenter - bossPosition;

                    var steal = GameObject.Instantiate(EffectManager.Instance.stealItemWui, Model.transform);
                    var component = steal.GetComponent<StealWeaponWui>();
                    component.Set(weapon.weaponData, bossTransform, direction, 3.0f, 1.0f, 1.5f);
                    StealWeaponWui = component;
                }
                else
                {
                    var give = GameObject.Instantiate(EffectManager.Instance.giveItemWui, Model.transform);
                    var component = give.GetComponent<ReturnWeaponWui>();
                    component.Set(weapon.weaponData);
                    ReturnWeaponWui = component;
                }
            }
            finally
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }

        public void SetHat(HatData hatData)
        {
            var head = Il2CppFindHelper.RuntimeGetComponentsInChildren<Transform>(Model, true).FirstOrDefault(t => t.name.Contains("Head") && t.name.Contains("end"));
            if (head == null)
            {
                head = Il2CppFindHelper.RuntimeGetComponentsInChildren<Transform>(Model, true).FirstOrDefault(t => t.name.Contains("Hat"));
            }

            if (head == null)
            {
                Plugin.Log.LogWarning("Need to check all character to find their head bone but zzzzzzz");
                return;
            }

            var renderer = playerRenderer;
            renderer.rendererObject.SetActive(true);
            try
            {
                renderer.SetHat(hatData);
                var hat = renderer.hatTransform;
                if (hat != null)
                {
                    hat.SetParent(head);
                    hat.position = head.position;
                }
            }
            finally
            {
                renderer.rendererObject.SetActive(false); // or a second body stands there
            }
        }

        public void OnDied()
        {
            Model.SetActive(false);
            isDead = true;
            ShowConstantAttacks(false);
        }

        internal float RespawnedAt { get; private set; } = -10f;

        public void Respawn(Vector3 position)
        {
            RespawnedAt = Time.unscaledTime;
            isDead = false;
            graveMarker?.Remove();
            graveMarker = null;
            Model.SetActive(true);
            Model.transform.position = position;
            ShowConstantAttacks(true);
        }

        /// <summary>Auras, shields and beams are not part of the model. What the final boss has taken stays away.</summary>
        private void ShowConstantAttacks(bool show)
        {
            foreach (var (weapon, attack) in constantAttacks)
            {
                if (attack != null)
                {
                    attack.gameObject.SetActive(show && !CustomInventoryHud.IsTaken(connectionId, weapon));
                }
            }
        }
    }
}

