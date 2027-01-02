using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Game.Items;
using Game.Player;
using Game.Items.Skills;
using Game.World.Blocks;
using Game.World.Rendering;
using Game.World.Generation;
using Game.World.Trees;

namespace Game.UI
{
    // Runtime-only UI geometry: no texture asset is needed for the view cone.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MinimapViewSector : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int segments = 24;
            const float halfAngle = 35f;
            float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * .5f;
            Vector2 centre = rectTransform.rect.center;
            mesh.AddVert(centre, color, Vector2.zero);
            Color edge = color;
            edge.a = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(-halfAngle, halfAngle, (float)i / segments) * Mathf.Deg2Rad;
                var point = centre + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                mesh.AddVert(point, edge, Vector2.zero);
                if (i > 0) mesh.AddTriangle(0, i, i + 1);
            }
        }
    }

    [ExecuteAlways]
    public sealed partial class EquipmentHud : MonoBehaviour
    {
        [Header("Panel frame")]
        [SerializeField] private RectTransform panelBorder;
        [Tooltip("Extra border space per side. X = left/right, Y = top/bottom.")]
        [SerializeField] private Vector2 panelBorderPadding = new Vector2(16f, 16f);

        [Header("Empty hand slots")]
        [SerializeField] private Sprite emptyLeftHandIcon;
        [SerializeField] private Sprite emptyRightHandIcon;

        [SerializeField] private Image[] icons = new Image[7];
        [SerializeField] private TMP_Text[] names = new TMP_Text[7];

        [Header("Active hand")]
        [SerializeField] private float activeHandBorderPadding = 4f;
        [SerializeField] private Color activeHandBorderColor = new Color(1f, 0.9f, 0.65f, 1f);
        private readonly Image[] activeHandBorders = new Image[2];

        [Header("Selected block")]
        [SerializeField] private float selectedBlockGap = 12f;
        [Header("Block picker")]
        [SerializeField] private TMP_FontAsset menuFont;
        [SerializeField] private Sprite blockPickerSeparator;
        [Header("Minimap")]
        [SerializeField] private Sprite minimapBackground;
        [SerializeField, Range(16f, 224f)] private float minimapWorldSpan = 128f;
        [SerializeField, Min(120f)] private float minimapSize = 240f;
        [SerializeField] private Vector2 minimapMargin = new Vector2(24f, 24f);
        private RectTransform minimapRoot, minimapViewport, minimapViewSector;
        private RawImage minimapImage;
        private TMP_Text minimapBiome;
        private Texture2D minimapTexture;
        private uint minimapRevision;
        private int minimapLastBiome = -1;
        private readonly RectTransform[] selectionFrames = new RectTransform[2];
        private readonly RawImage[] selectionIcons = new RawImage[2];

        public void SetSelectedBlock(int index, ItemPlacementSelection selection, BlockPlacementMode mode, ItemDefinition item = null)
        {
            if (index < 0 || index >= 2) return;
            var renderer = ChunkProceduralRenderer.Instance;
            Texture2D atlas = null;
            Rect uv = default;
            bool visible = selection.Kind == PlacementSelectionKind.Block && selection.Id > 0 && selection.Id <= byte.MaxValue &&
                renderer != null && renderer.TryGetBlockSideIcon((BlockId)selection.Id, out atlas, out uv,
                    halfBlock: mode == BlockPlacementMode.Half);
            if ((selection.Kind == PlacementSelectionKind.Item || selection.Kind == PlacementSelectionKind.Structure) && item != null &&
                (selection.Kind != PlacementSelectionKind.Structure || item.IsStructure))
            {
                var sprite = item.Icon != null ? item.Icon : item.WorldSprite;
                if (sprite != null) { atlas = sprite.texture; uv = SpriteUv(sprite); visible = true; }
            }
            if (selection.Kind == PlacementSelectionKind.Structure && selection.Id == (int)StructureDefinitionId.Pine)
            {
                atlas = GetPinePreview(); uv = new Rect(0, 0, 1, 1); visible = atlas != null;
            }
            if (!visible)
            {
                if (selectionFrames[index] != null) selectionFrames[index].gameObject.SetActive(false);
                return;
            }
            if (selectionFrames[index] == null)
            {
                var hand = (RectTransform)icons[index].transform.parent;
                var panel = (RectTransform)hand.parent;
                var original = icons[2].transform.parent.GetComponent<Image>();
                var frame = new GameObject("Selected block", typeof(RectTransform)).GetComponent<RectTransform>();
                frame.SetParent(panel, false);
                frame.anchorMin = frame.anchorMax = new Vector2(0f, 1f);
                frame.pivot = new Vector2(0.5f, 0f);
                frame.sizeDelta = ((RectTransform)original.transform).rect.size;
                frame.anchoredPosition = new Vector2(hand.anchorMin.x * panel.rect.width + hand.anchoredPosition.x + hand.rect.center.x,
                    panelBorderPadding.y + selectedBlockGap);
                AddSlotFrame(frame, panel.GetComponent<Image>(), original);
                var picture = new GameObject("Block icon", typeof(RectTransform)).GetComponent<RectTransform>();
                picture.SetParent(frame, false);
                picture.anchorMin = picture.anchorMax = new Vector2(0.5f, 0.5f);
                float size = Mathf.Max(1f, Mathf.Min(frame.rect.width, frame.rect.height) - 16f);
                picture.sizeDelta = new Vector2(size, size);
                var icon = picture.gameObject.AddComponent<RawImage>();
                icon.raycastTarget = false;
                selectionFrames[index] = frame;
                selectionIcons[index] = icon;
            }
            selectionIcons[index].texture = atlas;
            selectionIcons[index].uvRect = uv;
            if (atlas != null && uv.height > 0)
            {
                float aspect = atlas.width * uv.width / (atlas.height * uv.height);
                var frame = selectionFrames[index].rect;
                float size = Mathf.Max(1f, Mathf.Min(frame.width, frame.height) - 16f);
                selectionIcons[index].rectTransform.sizeDelta = new Vector2(size * Mathf.Min(1f, aspect), size * Mathf.Min(1f, 1f / aspect));
            }
            selectionFrames[index].gameObject.SetActive(true);
        }

        public void SetActiveHand(EquipmentSlot hand)
        {
            for (int i = 0; i < 2; i++)
            {
                if (icons[i] == null) continue;
                if (activeHandBorders[i] == null)
                {
                    var slot = icons[i].transform.parent;
                    var original = slot.GetComponent<Image>();
                    var rect = new GameObject("Active hand border", typeof(RectTransform)).GetComponent<RectTransform>();
                    rect.SetParent(slot, false);
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = Vector2.one * -activeHandBorderPadding;
                    rect.offsetMax = Vector2.one * activeHandBorderPadding;
                    var frame = rect.gameObject.AddComponent<Image>();
                    frame.sprite = original.sprite;
                    frame.type = Image.Type.Sliced;
                    frame.fillCenter = false;
                    frame.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
                    frame.color = activeHandBorderColor;
                    frame.raycastTarget = false;
                    activeHandBorders[i] = frame;
                }
                activeHandBorders[i].gameObject.SetActive(hand == (i == 0 ? EquipmentSlot.LeftHand : EquipmentSlot.RightHand));
            }
        }

        [Header("Item tooltip")]
        [SerializeField] private float tooltipWidth = 300f;
        [SerializeField] private float tooltipGap = 12f;
        private readonly ItemDefinition[] handItems = new ItemDefinition[2];
        private readonly Image[] durabilityBars = new Image[2];

        public void SetDurability(int index, float current, float maximum)
        {
            if (index < 0 || index >= 2 || icons[index] == null)
                return;
            if (durabilityBars[index] == null)
            {
                var rect = new GameObject("Durability bar", typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(icons[index].transform.parent, false);
                rect.anchorMin = new Vector2(0, 0);
                rect.anchorMax = new Vector2(0, 0);
                rect.pivot = new Vector2(0, 0);
                rect.sizeDelta = new Vector2(0, 5);
                rect.anchoredPosition = new Vector2(4, 2);
                var bar = rect.gameObject.AddComponent<Image>();
                bar.raycastTarget = false;
                bar.color = names[index].color;
                durabilityBars[index] = bar;
            }
            bool visible = maximum > 0 && current > 0 && current < maximum;
            var image = durabilityBars[index];
            image.gameObject.SetActive(visible);
            float width = Mathf.Max(0, ((RectTransform)icons[index].transform.parent).rect.width - 8);
            image.rectTransform.sizeDelta = new Vector2(width *
                Mathf.Clamp01(maximum > 0 ? current / maximum : 0), 5);
        }

        private readonly ItemSkillDefinition[] skillItems = new ItemSkillDefinition[5];
        private readonly TMP_Text[] skillKeys = new TMP_Text[5];
        private readonly EquipmentSlot[] skillSources = new EquipmentSlot[5];
        private static void AddSlotFrame(RectTransform frame, Image panelBackground, Image original)
        {
            var background = frame.gameObject.AddComponent<Image>();
            background.sprite = panelBackground.sprite;
            background.type = panelBackground.type;
            background.color = panelBackground.color;
            background.pixelsPerUnitMultiplier = panelBackground.pixelsPerUnitMultiplier;
            background.raycastTarget = false;
            var borderRect = new GameObject("Slot border", typeof(RectTransform)).GetComponent<RectTransform>();
            borderRect.SetParent(frame, false);
            borderRect.anchorMin = Vector2.zero;
            borderRect.anchorMax = Vector2.one;
            borderRect.offsetMin = borderRect.offsetMax = Vector2.zero;
            var border = borderRect.gameObject.AddComponent<Image>();
            border.sprite = original.sprite;
            border.type = original.type;
            border.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            border.color = original.color;
            border.fillCenter = original.fillCenter;
            border.raycastTarget = false;
        }

        private RectTransform sitePanel;
        private TMP_Text siteTitle;
        private readonly Image[] siteIcons = new Image[ConstructionSite.TorchIngredients.Length];
        private readonly TMP_Text[] siteNames = new TMP_Text[ConstructionSite.TorchIngredients.Length];
        private readonly TMP_Text[] siteCounts = new TMP_Text[ConstructionSite.TorchIngredients.Length];

        public void UpdateSitePanel(Unity.Entities.EntityManager manager, Unity.Entities.Entity player,
            Unity.Entities.DynamicBuffer<ItemDefinitionReference> library)
        {
            var mouse = Mouse.current;
            var camera = GetComponentInParent<Canvas>().worldCamera;
            int index = mouse == null || IsBlockPickerOpen ||
                (UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                ? -1 : ConstructionSite.FindHovered(manager, player);
            if (index < 0)
            {
                if (sitePanel != null) sitePanel.gameObject.SetActive(false);
                return;
            }
            var site = manager.GetBuffer<ConstructionSite>(player, true)[index];
            if (!ItemDefinitionReference.TryGet(library, site.BlueprintId, out var structure)) return;
            if (sitePanel == null)
            {
                sitePanel = PickerRect("Construction site", transform);
                sitePanel.pivot = new Vector2(.5f, 0);
                sitePanel.anchorMin = sitePanel.anchorMax = new Vector2(.5f, .5f);
                var handIcon = icons[0].rectTransform;
                var handSlot = (RectTransform)handIcon.parent;
                Vector2 slotSize = handSlot.rect.size;
                Vector2 iconSize = handIcon.rect.size;
                float rowHeight = slotSize.y + 8;
                float panelWidth = slotSize.x + 300;
                sitePanel.sizeDelta = new Vector2(panelWidth, 64 + rowHeight * siteIcons.Length);
                var background = sitePanel.gameObject.AddComponent<Image>();
                background.sprite = panelBorder.parent.GetComponent<Image>().sprite;
                background.raycastTarget = false;
                var border = Instantiate(panelBorder.GetComponent<Image>(), sitePanel, false);
                border.rectTransform.anchorMin = Vector2.zero;
                border.rectTransform.anchorMax = Vector2.one;
                border.rectTransform.offsetMin = -panelBorderPadding;
                border.rectTransform.offsetMax = panelBorderPadding;
                border.raycastTarget = false;
                var group = sitePanel.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                siteTitle = PickerText("Structure", sitePanel, 26);
                SetTextRect(siteTitle, panelWidth - 32, 36, 10);
                for (int i = 0; i < siteIcons.Length; i++)
                {
                    float top = 52 + rowHeight * i;
                    var slot = PickerRect("Material slot", sitePanel);
                    slot.anchorMin = slot.anchorMax = slot.pivot = new Vector2(0, 1);
                    slot.anchoredPosition = new Vector2(12, -top);
                    slot.sizeDelta = slotSize;
                    AddSlotFrame(slot, handSlot.parent.GetComponent<Image>(), icons[2].transform.parent.GetComponent<Image>());
                    var picture = PickerRect("Icon", slot);
                    picture.sizeDelta = iconSize;
                    siteIcons[i] = picture.gameObject.AddComponent<Image>();
                    siteIcons[i].preserveAspect = true;
                    siteNames[i] = PickerText("Material", sitePanel, 21);
                    SetTextRect(siteNames[i], 190, slotSize.y, top);
                    siteNames[i].rectTransform.anchoredPosition += new Vector2(24 + slotSize.x + 95 - panelWidth * .5f, 0);
                    siteNames[i].alignment = TextAlignmentOptions.MidlineLeft;
                    siteCounts[i] = PickerText("Count", sitePanel, 21);
                    SetTextRect(siteCounts[i], 66, slotSize.y, top);
                    siteCounts[i].rectTransform.anchoredPosition += new Vector2(panelWidth * .5f - 48, 0);
                }
            }
            sitePanel.gameObject.SetActive(true);
            siteTitle.text = structure.DisplayName;
            for (int i = 0; i < siteIcons.Length; i++)
            {
                if (!ItemDefinitionReference.TryGet(library, ConstructionSite.TorchIngredients[i], out var material)) continue;
                siteIcons[i].sprite = material.Icon;
                siteNames[i].text = material.DisplayName;
                siteCounts[i].text = site.Delivered(i) ? "1 / 1" : "0 / 1";
            }
            var root = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, mouse.position.ReadValue(), camera, out var pos);
            pos -= root.rect.center;
            float xMax = Mathf.Max(0, (root.rect.width - sitePanel.rect.width) * .5f - 12);
            float yMax = root.rect.height * .5f - sitePanel.rect.height - 12;
            float y = pos.y + 20;
            if (y > yMax) y = pos.y - sitePanel.rect.height - 20;
            sitePanel.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, -xMax, xMax),
                Mathf.Max(-root.rect.height * .5f + 12, y));
        }

        private RectTransform tooltip;
        private TMP_Text tooltipTitle;
        private TMP_Text tooltipDescription;
        private TMP_Text tooltipSource;
        private readonly Vector3[] corners = new Vector3[4];

        public void SetHandItem(int index, ItemDefinition item)
        {
            if (index >= 0 && index < handItems.Length)
                handItems[index] = item;
        }

        public void SetSkill(int index, ItemSkillDefinition skill, EquipmentSlot source)
        {
            if (index < 0 || index >= skillItems.Length)
                return;
            skillItems[index] = skill;
            skillSources[index] = source;
            if (skillKeys[index] == null && icons[index + 2] != null)
            {
                Transform key = icons[index + 2].transform.parent.Find("Key");
                if (key != null) skillKeys[index] = key.GetComponent<TMP_Text>();
            }
            if (skillKeys[index] != null)
            {
                string label = skill != null ? skill.InputBinding.Label(index) : (index + 1).ToString();
                if (skillKeys[index].text != label) skillKeys[index].text = label;
                skillKeys[index].enableAutoSizing = true;
                skillKeys[index].fontSizeMin = 8;
                skillKeys[index].fontSizeMax = 14;
            }
        }

        private void OnDisable()
        {
            CloseBlockPicker();
            if (tooltip != null)
                tooltip.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            UpdateProgressionDrag();
            if (Application.isPlaying) UpdateDiscoveryNotice();
            if (!Application.isPlaying)
                return;
            if (blockPicker != null)
            {
                UpdateBlockPicker();
                if (tooltip != null) tooltip.gameObject.SetActive(false);
                return;
            }
            if (progressionOverlay != null)
            {
                UpdateDiscoveryTooltip();
                return;
            }
            int hovered = -1;
            var mouse = Mouse.current;
            var canvas = GetComponent<Canvas>();
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (mouse != null && Time.timeScale > 0f)
            {
                for (int i = 0; i < 7 && i < icons.Length; i++)
                    if (icons[i] != null && (i < 2 ? handItems[i] != null : skillItems[i - 2] != null) &&
                        RectTransformUtility.RectangleContainsScreenPoint(
                            (RectTransform)icons[i].transform.parent, mouse.position.ReadValue(), camera))
                        hovered = i;
            }
            if (hovered < 0)
            {
                if (tooltip != null)
                    tooltip.gameObject.SetActive(false);
                return;
            }
            bool isSkill = hovered >= 2;
            string title;
            string description;
            if (isSkill)
            {
                var skill = skillItems[hovered - 2];
                title = string.IsNullOrEmpty(skill.DisplayName) ? skill.name : skill.DisplayName;
                description = skill.Description;
            }
            else
            {
                var item = handItems[hovered];
                title = string.IsNullOrEmpty(item.DisplayName) ? item.name : item.DisplayName;
                description = item.Description;
            }
            string source = isSkill
                ? (skillSources[hovered - 2] == EquipmentSlot.LeftHand ? "Left hand" : "Right hand")
                : null;
            ShowHudTooltip(title, description, source, (RectTransform)icons[hovered].transform.parent, panelBorder);
        }

        private void ShowHudTooltip(string title, string description, string source, RectTransform slot, RectTransform anchor)
        {
            if (tooltip == null) CreateTooltip();
            tooltip.gameObject.SetActive(true);
            bool isSkill = source != null;
            tooltipTitle.text = title;
            tooltipDescription.text = description ?? "";
            tooltipSource.gameObject.SetActive(isSkill);
            tooltipSource.text = source ?? "";
            var root = (RectTransform)transform;
            float width = Mathf.Min(tooltipWidth, root.rect.width - 24f);
            float titleHeight = Mathf.Max(26, tooltipTitle.GetPreferredValues(tooltipTitle.text, width - 32, 0).y);
            float descriptionHeight = string.IsNullOrEmpty(description) ? 0 :
                tooltipDescription.GetPreferredValues(tooltipDescription.text, width - 32, 0).y;
            float contentBottom = 16 + titleHeight;
            if (isSkill)
            {
                SetTextRect(tooltipSource, width - 32, 22, contentBottom + 4);
                contentBottom += 4 + 22;
            }
            float descriptionTop = contentBottom + (isSkill ? 16 : 8);
            float height = (descriptionHeight > 0
                ? descriptionTop + descriptionHeight
                : contentBottom) + 16;
            tooltip.sizeDelta = new Vector2(width, height);
            SetTextRect(tooltipTitle, width - 32, titleHeight, 16);
            SetTextRect(tooltipDescription, width - 32, descriptionHeight, descriptionTop);

            slot.GetWorldCorners(corners);
            float x = root.InverseTransformPoint((corners[1] + corners[2]) * 0.5f).x;
            anchor.GetWorldCorners(corners);
            float y = root.InverseTransformPoint(corners[1]).y + tooltipGap + panelBorderPadding.y;
            if (anchor == slot && y + height > root.rect.yMax - panelBorderPadding.y)
                y = root.InverseTransformPoint(corners[0]).y - tooltipGap - panelBorderPadding.y - height;
            x = Mathf.Clamp(x, root.rect.xMin + width * 0.5f + 8,
                root.rect.xMax - width * 0.5f - 8);
            tooltip.anchoredPosition = new Vector2(x, y);
            tooltip.SetAsLastSibling();
        }

        private void CreateTooltip()
        {
            tooltip = new GameObject("Item tooltip", typeof(RectTransform)).GetComponent<RectTransform>();
            tooltip.SetParent(transform, false);
            tooltip.anchorMin = tooltip.anchorMax = new Vector2(0.5f, 0.5f);
            tooltip.pivot = new Vector2(0.5f, 0);
            var background = tooltip.gameObject.AddComponent<Image>();
            background.sprite = panelBorder.parent.GetComponent<Image>().sprite;
            background.color = Color.white;
            background.raycastTarget = false;
            var frame = new GameObject("Border", typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(tooltip, false);
            frame.anchorMin = Vector2.zero;
            frame.anchorMax = Vector2.one;
            frame.offsetMin = -panelBorderPadding;
            frame.offsetMax = panelBorderPadding;
            var image = frame.gameObject.AddComponent<Image>();
            var original = panelBorder.GetComponent<Image>();
            image.sprite = original.sprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            image.raycastTarget = false;
            var diamond = new GameObject("Diamond", typeof(RectTransform)).GetComponent<RectTransform>();
            diamond.SetParent(frame, false);
            diamond.anchorMin = diamond.anchorMax = new Vector2(0.5f, 0f);
            diamond.pivot = new Vector2(0.5f, 0.5f);
            diamond.anchoredPosition = new Vector2(0f, panelBorderPadding.y);
            diamond.sizeDelta = new Vector2(6f, 6f);
            diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var diamondImage = diamond.gameObject.AddComponent<Image>();
            diamondImage.color = names[0].color;
            diamondImage.raycastTarget = false;
            tooltipTitle = TooltipText("Name", 22);
            tooltipDescription = TooltipText("Description", 17);
            tooltipSource = TooltipText("Source", 15);
        }

        private TMP_Text TooltipText(string objectName, float size)
        {
            var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(tooltip, false);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = names[0].font;
            text.fontSize = size;
            text.color = names[0].color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.richText = false;
            text.raycastTarget = false;
            return text;
        }

        private static void SetTextRect(TMP_Text text, float width, float height, float top)
        {
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(0, -top);
        }

        private static EquipmentHud pickerOwner;
        public static bool IsBlockPickerOpen => pickerOwner != null && pickerOwner.blockPicker != null;
        private RectTransform blockPicker;
        private Unity.Entities.World pickerWorld;
        private Unity.Entities.Entity pickerPlayer;
        private EquipmentSlot pickerSlot;
        private int pickerItem;
        private ItemDefinition[] pickerBlueprints;
        private enum RubedoTab { Blocks, Structures, Items }
        [Header("Rubedo Tabs")]
        [SerializeField] private Button rubedoPrimaryButton;
        [SerializeField] private Button rubedoSecondaryButton;
        private RectTransform pickerContent;
        private ScrollRect pickerScroll;
        private TMP_Text pickerHint;
        private readonly Button[] pickerPrimaryTabs = new Button[3];
        private readonly Button[] pickerSecondaryTabs = new Button[3];
        private RubedoTab pickerActiveTab;
        private Texture2D pinePreview;
        private int pinePreviewRevision = -1;
        private TreeResourcePreparationSystem pinePreviewSource;
        private Unity.Entities.SimulationSystemGroup pickerSimulation;
        private bool pickerSimulationWasEnabled;

        public static bool OpenBlockPicker(Unity.Entities.EntityManager manager,
            Unity.Entities.Entity player, EquipmentSlot slot, int item, ItemDefinition[] blueprints = null)
        {
            if (IsBlockPickerOpen || (!(blueprints is { Length: > 0 }) && ChunkProceduralRenderer.Instance?.AvailableBlocks == null)) return false;
            var hud = Object.FindAnyObjectByType<EquipmentHud>();
            if (hud == null) return false;
            if (hud.rubedoPrimaryButton == null || hud.rubedoSecondaryButton == null)
            {
                Debug.LogError("Assign the PrimaryButton and SecondaryButton prefabs for Rubedo tabs.", hud);
                return false;
            }
            var simulation = manager.World.GetExistingSystemManaged<Unity.Entities.SimulationSystemGroup>();
            if (simulation == null || !simulation.Enabled) return false;
            hud.pickerWorld = manager.World;
            hud.pickerPlayer = player;
            hud.pickerSlot = slot;
            hud.pickerItem = item;
            hud.pickerBlueprints = blueprints is { Length: > 0 } ? blueprints : null;
            hud.pickerSimulation = simulation;
            hud.pickerSimulationWasEnabled = simulation.Enabled;
            pickerOwner = hud;
            hud.CreateBlockPicker();
            simulation.Enabled = false;
            return true;
        }

        public static void CancelBlockPicker()
        {
            if (pickerOwner != null) pickerOwner.CloseBlockPicker();
        }

        private void CloseBlockPicker()
        {
            if (blockPicker != null)
            {
                blockPicker.gameObject.SetActive(false);
                Destroy(blockPicker.gameObject);
                blockPicker = null;
            }
            if (pickerWorld != null && pickerWorld.IsCreated && pickerSimulation != null)
                pickerSimulation.Enabled = pickerSimulationWasEnabled;
            pickerSimulation = null;
            pickerWorld = null;
            if (pickerOwner == this) pickerOwner = null;
        }

        private void UpdateBlockPicker()
        {
            if (pickerWorld == null || !pickerWorld.IsCreated ||
                !pickerWorld.EntityManager.Exists(pickerPlayer) ||
                !pickerWorld.EntityManager.HasBuffer<PlayerEquipmentSlot>(pickerPlayer) ||
                PlayerEquipmentUtility.GetItem(pickerWorld.EntityManager.GetBuffer<PlayerEquipmentSlot>(pickerPlayer, true),
                    pickerSlot) != pickerItem || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                CloseBlockPicker();
                return;
            }
            var keyboard = Keyboard.current;
            if (pickerBlueprints == null && keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                ShowRubedoTab(NextRubedoTab(pickerActiveTab, keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed));
                pickerPrimaryTabs[(int)pickerActiveTab].Select();
            }
        }

        private static RubedoTab NextRubedoTab(RubedoTab current, bool backwards) =>
            (RubedoTab)(((int)current + (backwards ? 2 : 1)) % 3);

        private void ChooseBlock(BlockId material, BlockPlacementMode mode)
            => ChoosePlacement(new ItemPlacementSelection { Kind = PlacementSelectionKind.Block, Id = (int)material }, mode);

        private void ChoosePlacement(ItemPlacementSelection selection, BlockPlacementMode mode = BlockPlacementMode.Full)
        {
            if (pickerWorld == null || !pickerWorld.IsCreated || !pickerWorld.EntityManager.Exists(pickerPlayer) ||
                !pickerWorld.EntityManager.HasBuffer<PlayerEquipmentSlot>(pickerPlayer))
            { CloseBlockPicker(); return; }
            var slots = pickerWorld.EntityManager.GetBuffer<PlayerEquipmentSlot>(pickerPlayer);
            for (int i = 0; i < slots.Length; i++)
            {
                var entry = slots[i];
                if (entry.Slot != pickerSlot || entry.Instance.DefinitionId != pickerItem) continue;
                entry.Instance.PlacementSelection = selection;
                entry.Instance.PlacementMode = mode;
                slots[i] = entry;
                break;
            }
            CloseBlockPicker();
        }

        private static RectTransform PickerRect(string title, Transform parent)
        {
            var rect = new GameObject(title, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private TMP_Text PickerText(string value, Transform parent, float size)
        {
            var rect = PickerRect(value, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = value;
            text.font = menuFont != null ? menuFont : names[0].font;
            text.fontSize = size;
            text.color = names[0].color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        private Image ApplyPickerFrame(RectTransform panel)
        {
            var background = panel.gameObject.AddComponent<Image>();
            var originalBackground = panelBorder.parent.GetComponent<Image>();
            background.sprite = originalBackground.sprite;
            background.color = originalBackground.color;
            background.type = originalBackground.type;
            var frame = PickerRect("Frame", panel);
            frame.anchorMin = Vector2.zero; frame.anchorMax = Vector2.one;
            frame.offsetMin = -panelBorderPadding; frame.offsetMax = panelBorderPadding;
            var border = frame.gameObject.AddComponent<Image>();
            var originalBorder = panelBorder.GetComponent<Image>();
            border.sprite = originalBorder.sprite; border.type = originalBorder.type;
            border.color = originalBorder.color; border.pixelsPerUnitMultiplier = originalBorder.pixelsPerUnitMultiplier;
            border.raycastTarget = false;
            return background;
        }

        private void CreateBlockPicker()
        {
            if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
            blockPicker = PickerRect("Rubedo picker", transform);
            blockPicker.anchorMin = Vector2.zero;
            blockPicker.anchorMax = Vector2.one;
            blockPicker.offsetMin = blockPicker.offsetMax = Vector2.zero;
            var shade = blockPicker.gameObject.AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, .65f);
            var panel = PickerRect("Window", blockPicker);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(700f, 600f);
            ApplyPickerFrame(panel);
            var title = PickerText(pickerBlueprints == null ? "Rubedo" : "Choose Blueprint", panel, 30f);
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(.5f, 1f);
            title.rectTransform.sizeDelta = new Vector2(600f, 42f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            float diamondOffset = title.GetPreferredValues(title.text).x * .5f + 22f;
            foreach (float side in new[] { -1f, 1f })
            {
                var diamond = PickerRect(side < 0 ? "Title left diamond" : "Title right diamond", panel);
                diamond.anchorMin = diamond.anchorMax = new Vector2(.5f, 1f);
                diamond.anchoredPosition = new Vector2(side * diamondOffset, -30f);
                diamond.sizeDelta = new Vector2(7f, 7f);
                diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var decoration = diamond.gameObject.AddComponent<Image>();
                decoration.color = title.color;
                decoration.raycastTarget = false;
            }
            var close = PickerRect("Close", panel);
            close.anchorMin = close.anchorMax = new Vector2(1f, 1f);
            close.anchoredPosition = new Vector2(-25f, -25f);
            close.sizeDelta = new Vector2(32f, 32f);
            close.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, .06f);
            close.gameObject.AddComponent<Button>().onClick.AddListener(CloseBlockPicker);
            var closeText = PickerText("×", close, 24f);
            closeText.rectTransform.anchorMin = Vector2.zero; closeText.rectTransform.anchorMax = Vector2.one;
            closeText.rectTransform.offsetMin = closeText.rectTransform.offsetMax = Vector2.zero;
            var hint = PickerText("", panel, 16f);
            pickerHint = hint;
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, 0f);
            hint.rectTransform.sizeDelta = new Vector2(650f, 30f);
            hint.rectTransform.anchoredPosition = new Vector2(0f, 22f);
            var separator = PickerRect("Footer separator", panel);
            separator.anchorMin = separator.anchorMax = new Vector2(.5f, 0f);
            separator.anchoredPosition = new Vector2(0f, 55f);
            separator.sizeDelta = new Vector2(652f, 140f);
            var separatorImage = separator.gameObject.AddComponent<Image>();
            separatorImage.sprite = blockPickerSeparator;
            separatorImage.raycastTarget = false;

            for (int tabIndex = 0; pickerBlueprints == null && tabIndex < 3; tabIndex++)
            {
                var tab = (RubedoTab)tabIndex;
                var rect = PickerRect(tab.ToString(), panel);
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
                rect.anchoredPosition = new Vector2((tabIndex - 1) * 208f, -80f);
                rect.sizeDelta = new Vector2(196f, 40f);
                pickerPrimaryTabs[tabIndex] = CreateRubedoTabButton(rubedoPrimaryButton, rect, tab);
                pickerSecondaryTabs[tabIndex] = CreateRubedoTabButton(rubedoSecondaryButton, rect, tab);
            }
            var scrollRect = PickerRect("Choices", panel);
            scrollRect.anchorMin = Vector2.zero; scrollRect.anchorMax = Vector2.one;
            scrollRect.offsetMin = new Vector2(24f, 72f); scrollRect.offsetMax = new Vector2(-24f, -112f);
            var scroll = scrollRect.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;
            var viewport = PickerRect("Viewport", scrollRect);
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            viewport.gameObject.AddComponent<RectMask2D>();
            // A transparent graphic receives wheel/drag events in empty grid space.
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            var content = PickerRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1f); content.sizeDelta = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(100f, 120f); grid.spacing = new Vector2(8f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 6;
            grid.childAlignment = TextAnchor.UpperCenter;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport; scroll.content = content;
            pickerContent = content; pickerScroll = scroll;
            var selection = PlayerEquipmentUtility.GetInstance(pickerWorld.EntityManager.GetBuffer<PlayerEquipmentSlot>(pickerPlayer, true), pickerSlot).PlacementSelection;
            if (pickerBlueprints != null)
            {
                pickerHint.text = "Choose a blueprint   •   Esc: close";
                foreach (var blueprint in pickerBlueprints)
                {
                    if (blueprint == null) continue;
                    var sprite = blueprint.Icon != null ? blueprint.Icon : blueprint.WorldSprite;
                    if (sprite == null) continue;
                    AddPlacementChoice(content, blueprint.DisplayName, sprite.texture, SpriteUv(sprite),
                        new ItemPlacementSelection { Kind = PlacementSelectionKind.Structure, Id = blueprint.Id });
                }
            }
            else ShowRubedoTab(selection.Kind == PlacementSelectionKind.Item ? RubedoTab.Items :
                selection.Kind == PlacementSelectionKind.Structure ? RubedoTab.Structures : RubedoTab.Blocks);
            blockPicker.SetAsLastSibling();
        }

        private Button CreateRubedoTabButton(Button prefab, RectTransform parent, RubedoTab tab)
        {
            var button = Instantiate(prefab, parent, false);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => ShowRubedoTab(tab));
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = tab.ToString();
                label.enableAutoSizing = true; label.fontSize = 22f;
                label.fontSizeMin = 16f; label.fontSizeMax = 22f;
            }
            return button;
        }

        private void ShowRubedoTab(RubedoTab tab)
        {
            pickerActiveTab = tab;
            for (int i = pickerContent.childCount - 1; i >= 0; i--)
            {
                var child = pickerContent.GetChild(i).gameObject;
                child.SetActive(false); Destroy(child);
            }
            for (int i = 0; i < pickerPrimaryTabs.Length; i++)
            {
                pickerPrimaryTabs[i].gameObject.SetActive(i == (int)tab);
                pickerSecondaryTabs[i].gameObject.SetActive(i != (int)tab);
            }
            pickerHint.text = tab == RubedoTab.Blocks ? "Choose a block and its shape   •   Tab: switch   •   Esc: close" :
                "Choose " + (tab == RubedoTab.Items ? "an item" : "a structure") + ", then click a Top   •   Tab: switch   •   Esc: close";
            if (tab == RubedoTab.Items || tab == RubedoTab.Structures)
            {
                if (tab == RubedoTab.Structures)
                    AddPlacementChoice(pickerContent, "Pine", GetPinePreview(), new Rect(0, 0, 1, 1),
                        new ItemPlacementSelection { Kind = PlacementSelectionKind.Structure, Id = (int)StructureDefinitionId.Pine });
                using var library = pickerWorld.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<ItemDefinitionReference>());
                if (library.CalculateEntityCount() == 1)
                {
                    var definitions = new System.Collections.Generic.List<ItemDefinition>();
                    foreach (var reference in pickerWorld.EntityManager.GetBuffer<ItemDefinitionReference>(library.GetSingletonEntity(), true))
                        if (reference.Definition.Value != null && reference.Definition.Value.WorldSprite != null &&
                            reference.Definition.Value.IsStructure == (tab == RubedoTab.Structures)) definitions.Add(reference.Definition.Value);
                    definitions.Sort((a, b) => a.Id.CompareTo(b.Id));
                    foreach (var definition in definitions)
                    {
                        var sprite = definition.Icon != null ? definition.Icon : definition.WorldSprite;
                        AddPlacementChoice(pickerContent, definition.DisplayName, sprite.texture, SpriteUv(sprite),
                            new ItemPlacementSelection { Kind = definition.IsStructure ? PlacementSelectionKind.Structure : PlacementSelectionKind.Item, Id = definition.Id });
                    }
                }
            }
            else
            {
                var seen = new System.Collections.Generic.HashSet<BlockId>();
                foreach (var block in ChunkProceduralRenderer.Instance.AvailableBlocks)
                {
                    if (!IsRubedoMaterial(block.BlockId) || !seen.Add(block.BlockId)) continue;
                    AddBlockChoice(pickerContent, block.BlockId, BlockPlacementMode.Full);
                    AddBlockChoice(pickerContent, block.BlockId, BlockPlacementMode.Half);
                }
            }
            Canvas.ForceUpdateCanvases();
            pickerScroll.verticalNormalizedPosition = 1f;
        }

        private static bool IsRubedoMaterial(BlockId material) =>
            material == BlockId.Stone || material == BlockId.Sand ||
            material == BlockId.Turf || material == BlockId.OceanWater;

        private void AddBlockChoice(Transform parent, BlockId material, BlockPlacementMode mode)
        {
            if (!ChunkProceduralRenderer.Instance.TryGetBlockSideIcon(material, out var atlas, out var uv,
                    halfBlock: mode == BlockPlacementMode.Half)) return;
            AddPlacementChoice(parent, System.Text.RegularExpressions.Regex.Replace(material.ToString(), "([a-z])([A-Z])", "$1 $2") + "\n" + mode,
                atlas, uv, new ItemPlacementSelection { Kind = PlacementSelectionKind.Block, Id = (int)material }, mode);
        }

        private void AddPlacementChoice(Transform parent, string title, Texture2D atlas, Rect uv,
            ItemPlacementSelection selection, BlockPlacementMode mode = BlockPlacementMode.Full)
        {
            var cell = PickerRect(title, parent);
            var frame = PickerRect("Slot", cell);
            frame.anchorMin = frame.anchorMax = new Vector2(.5f, 1f);
            frame.pivot = new Vector2(.5f, 1f); frame.sizeDelta = new Vector2(76f, 76f);
            var image = frame.gameObject.AddComponent<Image>();
            var original = icons[2].transform.parent.GetComponent<Image>();
            image.sprite = original.sprite; image.type = original.type; image.color = original.color;
            image.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            var current = PlayerEquipmentUtility.GetInstance(
                pickerWorld.EntityManager.GetBuffer<PlayerEquipmentSlot>(pickerPlayer, true), pickerSlot);
            if (current.PlacementSelection.Kind == selection.Kind && current.PlacementSelection.Id == selection.Id &&
                (selection.Kind != PlacementSelectionKind.Block || current.PlacementMode == mode))
                image.color = activeHandBorderColor;
            var button = frame.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(() => ChoosePlacement(selection, mode));
            var picture = PickerRect("Icon", frame);
            picture.anchorMin = picture.anchorMax = new Vector2(.5f, .5f);
            picture.sizeDelta = new Vector2(60f, 60f);
            if (atlas != null && uv.height > 0)
            {
                float aspect = atlas.width * uv.width / (atlas.height * uv.height);
                picture.sizeDelta = new Vector2(60f * Mathf.Min(1f, aspect), 60f * Mathf.Min(1f, 1f / aspect));
            }
            var icon = picture.gameObject.AddComponent<RawImage>();
            icon.texture = atlas; icon.uvRect = uv; icon.raycastTarget = false;
            icon.enabled = atlas != null;
            var label = PickerText(title, cell, 14f);
            label.enableAutoSizing = true; label.fontSizeMin = 11f; label.fontSizeMax = 14f;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, 0f);
            label.rectTransform.pivot = new Vector2(.5f, 0f); label.rectTransform.sizeDelta = new Vector2(100f, 42f);
        }

        private static Rect SpriteUv(Sprite sprite)
        {
            var rect = sprite.textureRect;
            return new Rect(rect.x / sprite.texture.width, rect.y / sprite.texture.height,
                rect.width / sprite.texture.width, rect.height / sprite.texture.height);
        }

        private Texture2D GetPinePreview()
        {
            var world = Game.Scenes.GameSessionWorld.ActiveWorld;
            var resources = world != null && world.IsCreated ? world.GetExistingSystemManaged<TreeResourcePreparationSystem>() : null;
            if (resources == null || !resources.Ready || resources.Diffuse == null) return null;
            if (pinePreview != null && pinePreviewSource == resources && pinePreviewRevision == resources.Revision) return pinePreview;
            var images = resources.FindImages(new ChunkTree { Seed = resources.BaseSeed, GeneratorVersion = 1 });
            if (images == null || images.Data == null) return null;
            if (pinePreview != null) Destroy(pinePreview);
            pinePreview = new Texture2D(TreeResourcePreparationSystem.Width, TreeResourcePreparationSystem.Height, TextureFormat.RGBA32, false)
                { name = "Rubedo pine preview", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Graphics.CopyTexture(resources.Diffuse, images.FirstSlice, 0, pinePreview, 0, 0);
            pinePreviewSource = resources; pinePreviewRevision = resources.Revision;
            return pinePreview;
        }

        private const int TerrainMapSize = 256;
        private static readonly Color32 UnknownTerrain = new Color32(22, 25, 25, 255);
        private sealed class MinimapChunk
        {
            public Unity.Entities.Entity Entity;
            public uint Revision, Seen;
            public readonly ChunkSurfaceSample[] Surface = new ChunkSurfaceSample[256];
            public readonly Color32[] Pixels = new Color32[256];
        }
        private readonly System.Collections.Generic.Dictionary<Unity.Mathematics.int2, MinimapChunk> minimapChunks = new();
        private readonly System.Collections.Generic.HashSet<Unity.Mathematics.int2> minimapDirty = new();
        private readonly System.Collections.Generic.List<Unity.Mathematics.int2> minimapRemoved = new();
        private readonly Color32[] minimapEmptyTile = new Color32[256];
        private Unity.Mathematics.int2 minimapChunkMinimum;
        private uint minimapFrame;
        private bool minimapUploadPending;

        private void ResetTerrainMinimap(uint revision)
        {
            minimapChunks.Clear(); minimapDirty.Clear();
            if (minimapTexture == null)
                minimapTexture = new Texture2D(TerrainMapSize, TerrainMapSize, TextureFormat.RGBA32, false)
                {
                    name = "Sky-visible terrain minimap", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat
                };
            var empty = new Color32[TerrainMapSize * TerrainMapSize];
            for (int i = 0; i < empty.Length; i++) empty[i] = UnknownTerrain;
            for (int i = 0; i < minimapEmptyTile.Length; i++) minimapEmptyTile[i] = UnknownTerrain;
            minimapTexture.SetPixels32(empty);
            minimapImage.texture = minimapTexture;
            minimapUploadPending = true;
            minimapRevision = revision;
        }

        private void DirtyMinimapChunk(Unity.Mathematics.int2 coordinate)
        {
            minimapDirty.Add(coordinate);
            minimapDirty.Add(coordinate + new Unity.Mathematics.int2(1, 0));
            minimapDirty.Add(coordinate + new Unity.Mathematics.int2(-1, 0));
            minimapDirty.Add(coordinate + new Unity.Mathematics.int2(0, 1));
            minimapDirty.Add(coordinate + new Unity.Mathematics.int2(0, -1));
        }

        public void SetMinimapChunk(Unity.Mathematics.int2 coordinate, Unity.Entities.Entity entity, uint revision,
            Unity.Entities.DynamicBuffer<ChunkSurfaceSample> surface)
        {
            var local = coordinate - minimapChunkMinimum;
            if (minimapTexture == null || surface.Length != 256 ||
                Unity.Mathematics.math.any(local < 0) || Unity.Mathematics.math.any(local >= 16)) return;
            bool added = !minimapChunks.TryGetValue(coordinate, out var cached);
            if (added) minimapChunks.Add(coordinate, cached = new MinimapChunk());
            cached.Seen = minimapFrame;
            if (!added && cached.Entity == entity && cached.Revision == revision) return;
            cached.Entity = entity; cached.Revision = revision;
            for (int i = 0; i < 256; i++) cached.Surface[i] = surface[i];
            DirtyMinimapChunk(coordinate);
        }

        private float MinimapHeightAt(int x, int z, float fallback)
        {
            var coordinate = new Unity.Mathematics.int2(Mathf.FloorToInt(x / 16f), Mathf.FloorToInt(z / 16f));
            if (!minimapChunks.TryGetValue(coordinate, out var cached)) return fallback;
            var sample = cached.Surface[(z - coordinate.y * 16) * 16 + x - coordinate.x * 16];
            return sample.Material == BlockId.Air ? fallback : sample.HeightHalf * .5f;
        }

        private void UploadMinimapTile(Unity.Mathematics.int2 coordinate, Color32[] pixels)
        {
            // A fixed-size ring avoids moving/rebuilding terrain pixels while
            // walking. The viewport scrolls through this texture using UVs.
            int x = TerrainMinimapUtility.RingTileOffset(coordinate.x);
            int z = TerrainMinimapUtility.RingTileOffset(coordinate.y);
            minimapTexture.SetPixels32(x, z, 16, 16, pixels);
            minimapUploadPending = true;
        }

        public void EndMinimapFrame()
        {
            if (minimapTexture == null) return;
            minimapRemoved.Clear();
            foreach (var pair in minimapChunks)
                if (pair.Value.Seen != minimapFrame) minimapRemoved.Add(pair.Key);
            foreach (var coordinate in minimapRemoved)
            {
                minimapChunks.Remove(coordinate);
                UploadMinimapTile(coordinate, minimapEmptyTile);
                DirtyMinimapChunk(coordinate);
            }
            foreach (var coordinate in minimapDirty)
            {
                if (!minimapChunks.TryGetValue(coordinate, out var cached)) continue;
                for (int z = 0; z < 16; z++) for (int x = 0; x < 16; x++)
                {
                    int i = z * 16 + x;
                    var sample = cached.Surface[i];
                    Color baseColor = TerrainMinimapColor(sample.Material);
                    float height = sample.HeightHalf * .5f;
                    int worldX = coordinate.x * 16 + x, worldZ = coordinate.y * 16 + z;
                    float gradient = height - MinimapHeightAt(worldX - 1, worldZ, height) +
                        height - MinimapHeightAt(worldX, worldZ + 1, height);
                    float shade = Mathf.Clamp(1f + gradient * .09f, .65f, 1.2f);
                    cached.Pixels[i] = new Color(baseColor.r * shade, baseColor.g * shade, baseColor.b * shade, 1f);
                }
                UploadMinimapTile(coordinate, cached.Pixels);
            }
            minimapDirty.Clear();
            if (minimapUploadPending)
            {
                minimapTexture.Apply(false, false);
                minimapUploadPending = false;
            }
        }

        private static Color32 TerrainMinimapColor(BlockId material) => material switch
        {
            BlockId.Dirt => new Color32(117, 91, 66, 255),
            BlockId.Stone => new Color32(105, 112, 110, 255),
            BlockId.Sand => new Color32(180, 169, 125, 255),
            BlockId.OceanWater => new Color32(35, 78, 98, 255),
            BlockId.RiverWater => new Color32(49, 95, 110, 255),
            BlockId.Snow => new Color32(205, 220, 225, 255),
            BlockId.PlainsGrass or BlockId.PlainsHighGrass => new Color32(126, 145, 75, 255),
            BlockId.Turf or BlockId.MeadowHighGrass => new Color32(100, 155, 85, 255),
            BlockId.DarkForestGrass => new Color32(49, 95, 61, 255),
            _ => UnknownTerrain
        };

        public void SetMinimap(WorldMinimapInfo info,
            Unity.Entities.DynamicBuffer<WorldMinimapCell> cells, Unity.Mathematics.float3 player,
            ViewDirection view)
        {
            if (info.Resolution < 2 || info.WorldSize <= 0 || cells.Length != info.Resolution * info.Resolution) return;
            if (minimapRoot == null) CreateMinimap();
            var intoWorld = ViewDirectionUtility.GetAwayFromCameraOffset(view);
            float facingAngle = Mathf.Atan2(-intoWorld.x, intoWorld.z) * Mathf.Rad2Deg;
            minimapViewSector.localRotation = Quaternion.Euler(0f, 0f, facingAngle);
            if (minimapTexture == null || minimapRevision != info.Revision) ResetTerrainMinimap(info.Revision);
            // Only move the cached image. Neither sampling nor texture upload
            // depends on player movement, camera zoom, or view rotation.
            float side = Mathf.Max(120f, minimapSize);
            minimapRoot.sizeDelta = new Vector2(side, side + 68f);
            minimapRoot.anchoredPosition = -minimapMargin;
            minimapFrame++;
            minimapChunkMinimum = (Unity.Mathematics.int2)Unity.Mathematics.math.floor(player.xz / 16f) - 8;
            float uvSpan = Mathf.Clamp(minimapWorldSpan, 16f, 224f) / TerrainMapSize;
            minimapImage.rectTransform.sizeDelta = Vector2.one * (side - 36f);
            var terrainUv = TerrainMinimapUtility.RingUv(player.xz);
            minimapImage.uvRect = new Rect(terrainUv.x - uvSpan * .5f, terrainUv.y - uvSpan * .5f, uvSpan, uvSpan);
            var uv = info.ToWorldUv(player.xz);
            WorldBiome biome = WorldBiome.Ocean;
            if (Unity.Mathematics.math.all(uv >= 0f) && Unity.Mathematics.math.all(uv <= 1f))
            {
                var sample = (Unity.Mathematics.int2)Unity.Mathematics.math.round(uv * (info.Resolution - 1));
                biome = cells[sample.x + sample.y * info.Resolution].Biome;
            }
            if (minimapLastBiome != (int)biome)
            {
                minimapBiome.text = System.Text.RegularExpressions.Regex.Replace(biome.ToString(), "([a-z])([A-Z])", "$1 $2");
                minimapLastBiome = (int)biome;
            }
        }

        private void CreateMinimap()
        {
            minimapRoot = PickerRect("Minimap", transform);
            minimapRoot.anchorMin = minimapRoot.anchorMax = minimapRoot.pivot = Vector2.one;
            var background = minimapRoot.gameObject.AddComponent<Image>();
            background.sprite = minimapBackground != null ? minimapBackground : panelBorder.parent.GetComponent<Image>().sprite;
            background.color = new Color(1f, 1f, 1f, .9411765f);
            background.raycastTarget = false;
            var mapArea = PickerRect("Map area", minimapRoot);
            mapArea.anchorMin = new Vector2(0f, 0f); mapArea.anchorMax = Vector2.one;
            mapArea.offsetMin = new Vector2(18f, 52f); mapArea.offsetMax = new Vector2(-18f, -52f);
            minimapViewport = PickerRect("Viewport", mapArea);
            minimapViewport.anchorMin = Vector2.zero; minimapViewport.anchorMax = Vector2.one;
            minimapViewport.offsetMin = minimapViewport.offsetMax = Vector2.zero;
            var ocean = minimapViewport.gameObject.AddComponent<Image>();
            ocean.color = DiamondSquarePreview.GetBiomeColor(WorldBiome.Ocean); ocean.raycastTarget = false;
            minimapViewport.gameObject.AddComponent<RectMask2D>();
            var picture = PickerRect("Cached terrain", minimapViewport);
            picture.anchorMin = picture.anchorMax = new Vector2(.5f, .5f);
            minimapImage = picture.gameObject.AddComponent<RawImage>(); minimapImage.raycastTarget = false;
            var frame = PickerRect("Frame", minimapRoot);
            frame.anchorMin = Vector2.zero; frame.anchorMax = Vector2.one;
            frame.offsetMin = frame.offsetMax = Vector2.zero;
            var original = panelBorder.GetComponent<Image>();
            var border = frame.gameObject.AddComponent<Image>();
            border.sprite = original.sprite; border.type = original.type; border.color = original.color;
            border.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier; border.raycastTarget = false;
            minimapViewSector = PickerRect("Camera view sector", mapArea);
            minimapViewSector.anchorMin = minimapViewSector.anchorMax = new Vector2(.5f, .5f);
            minimapViewSector.sizeDelta = new Vector2(108f, 108f);
            var sector = minimapViewSector.gameObject.AddComponent<MinimapViewSector>();
            Color sectorColor = names[0].color;
            sectorColor.a = .55f;
            sector.color = sectorColor;
            sector.raycastTarget = false;
            foreach (float size in new[] { 11f, 7f })
            {
                var marker = PickerRect(size > 7f ? "Marker outline" : "Player marker", mapArea);
                marker.anchorMin = marker.anchorMax = new Vector2(.5f, .5f);
                marker.sizeDelta = Vector2.one * size;
                marker.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var image = marker.gameObject.AddComponent<Image>();
                image.color = size > 7f ? new Color(.08f, .08f, .06f, 1f) : names[0].color;
                image.raycastTarget = false;
            }
            var north = PickerText("N", mapArea, 16f);
            north.rectTransform.anchorMin = north.rectTransform.anchorMax = new Vector2(.5f, 1f);
            north.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            north.rectTransform.sizeDelta = new Vector2(28f, 24f);
            minimapBiome = PickerText("", minimapRoot, 17f);
            minimapBiome.rectTransform.anchorMin = minimapBiome.rectTransform.anchorMax = new Vector2(.5f, 0f);
            minimapBiome.rectTransform.pivot = new Vector2(.5f, 0f);
            minimapBiome.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            minimapBiome.rectTransform.sizeDelta = new Vector2(240f, 28f);
            if (blockPicker != null) blockPicker.SetAsLastSibling();
        }

        private void OnDestroy()
        {
            CloseBlockPicker();
            if (minimapTexture != null) Destroy(minimapTexture);
            if (pinePreview != null) Destroy(pinePreview);
        }

        private void OnEnable() => ApplyBorderPadding();

        private void OnValidate() => ApplyBorderPadding();

        private void ApplyBorderPadding()
        {
            if (panelBorder == null)
                return;

            // Stretch relative to the background so resizing the panel also
            // preserves the configured expansion without a per-frame update.
            panelBorder.anchorMin = Vector2.zero;
            panelBorder.anchorMax = Vector2.one;
            panelBorder.offsetMin = -panelBorderPadding;
            panelBorder.offsetMax = panelBorderPadding;
        }

        public void SetSlot(int index, Sprite icon, string title)
        {
            if (index < 0 || index >= icons.Length || index >= names.Length ||
                icons[index] == null || names[index] == null)
                return;
            if (index == 0 && icon == null && title == "—")
                icon = emptyLeftHandIcon;
            else if (index == 1 && icon == null && title == "—")
                icon = emptyRightHandIcon;
            else if (index == 1 && icon == null && title == "—")
                icon = emptyRightHandIcon;
            if (index == 0 && icon == null && title == "—")
                icon = emptyLeftHandIcon;
            if (icons[index].sprite != icon)
                icons[index].sprite = icon;
            icons[index].preserveAspect = true;
            icons[index].enabled = icon != null;
            string fallback = icon != null ? "" : title;
            if (names[index].text != fallback)
                names[index].text = fallback;
        }
    }
}
