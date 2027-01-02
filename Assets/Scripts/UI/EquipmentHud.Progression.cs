using System.Collections.Generic;
using Game.Items;
using Game.Player;
using Game.World.Saving;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    public sealed partial class EquipmentHud
    {
        private static readonly int[] DiscoveryIds = { 4, 6, 9, 8, 10, 16, 13, 12, 11, 21, 22, 17, 1, 7, 20, 2, 14 };
        private static readonly Vector2[] DiscoveryPositions = {
            Vector2.zero, new Vector2(176, 0), new Vector2(352, 232), new Vector2(352, 116),
            new Vector2(352, 0), new Vector2(352, -116), new Vector2(912, -116),
            new Vector2(560, 232), new Vector2(560, 116), new Vector2(560, -116), new Vector2(736, -116),
            new Vector2(736, 116), new Vector2(912, 116), new Vector2(0, 116), new Vector2(352, -232), new Vector2(1088, 116), new Vector2(1088, -116)
        };
        private static readonly Color DiscoveryGold = new Color(.89f, .72f, .39f);
        private static readonly Color DiscoveryGray = new Color(.49f, .49f, .49f);
        private readonly HashSet<int> discovered = new();
        private readonly ItemDefinition[] discoveryItems = new ItemDefinition[DiscoveryIds.Length];
        private Unity.Entities.World discoveryWorld;
        private WorldStateSystem discoveryState;
        private RectTransform progressionOverlay;
        private readonly Queue<int> discoveryNotices = new();
        private RectTransform discoveryNotice;
        private float discoveryNoticeUntil;

        private void RecordDiscovery(int id)
        {
            if (System.Array.IndexOf(DiscoveryIds, id) < 0) return;
            if (!discovered.Add(id)) return;
            discoveryNotices.Enqueue(id);
            discoveryState?.RecordDiscovery(id);
        }

        private void UpdateDiscoveryNotice()
        {
            if (discoveryNotice != null)
            {
                if (Time.unscaledTime < discoveryNoticeUntil) return;
                discoveryNotice.gameObject.SetActive(false);
                Destroy(discoveryNotice.gameObject);
                discoveryNotice = null;
            }
            if (discoveryNotices.Count == 0 || progressionOverlay != null || blockPicker != null) return;

            int id = discoveryNotices.Dequeue();
            var item = discoveryItems[System.Array.IndexOf(DiscoveryIds, id)];
            if (item == null) return;

            string verb = id is 4 or 7 or 8 or 9 ? "Found" : "Obtained";
            discoveryNotice = PickerRect("Discovery notice", transform);
            discoveryNotice.anchorMin = discoveryNotice.anchorMax = new Vector2(.5f, 1);
            discoveryNotice.pivot = new Vector2(.5f, 1);
            discoveryNotice.anchoredPosition = new Vector2(0, -32);
            discoveryNotice.sizeDelta = new Vector2(360, 72);
            ApplyPickerFrame(discoveryNotice);
            var group = discoveryNotice.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            var icon = PickerRect("Item icon", discoveryNotice);
            icon.anchoredPosition = new Vector2(-140, 0);
            icon.sizeDelta = new Vector2(44, 44);
            var image = icon.gameObject.AddComponent<Image>();
            image.sprite = item.Icon;
            image.enabled = image.sprite != null;
            image.preserveAspect = true;
            var caption = PickerText($"{verb} {item.DisplayName}", discoveryNotice, 22);
            caption.rectTransform.sizeDelta = new Vector2(272, 66);
            caption.rectTransform.anchoredPosition = new Vector2(32, 0);
            caption.richText = false;
            discoveryNoticeUntil = Time.unscaledTime + 3f;
        }
        private readonly RectTransform[] discoveryNodes = new RectTransform[DiscoveryIds.Length];

        private void UpdateDiscoveryTooltip()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var canvas = GetComponent<Canvas>();
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (mouse != null && !draggingProgression && progressionViewport != null)
            {
                var pointer = mouse.position.ReadValue();
                if (RectTransformUtility.RectangleContainsScreenPoint(progressionViewport, pointer, camera))
                {
                    for (int i = 0; i < discoveryNodes.Length; i++)
                    {
                        var node = discoveryNodes[i];
                        var item = discoveryItems[i];
                        if (node == null || item == null ||
                            !RectTransformUtility.RectangleContainsScreenPoint(node, pointer, camera)) continue;
                        ShowHudTooltip(string.IsNullOrEmpty(item.DisplayName) ? item.name : item.DisplayName,
                            item.Description, null, node, node);
                        return;
                    }
                }
            }
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }
        private RectTransform progressionViewport;
        private RectTransform progressionTree;
        private bool draggingProgression;
        private Vector2 lastProgressionPointer;

        private void UpdateProgressionDrag()
        {
            if (progressionOverlay == null || progressionTree == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || !mouse.leftButton.isPressed)
            {
                draggingProgression = false;
                return;
            }

            var canvas = GetComponentInParent<Canvas>();
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var pointer = mouse.position.ReadValue();
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(progressionViewport, pointer, camera, out var local))
                return;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                draggingProgression = RectTransformUtility.RectangleContainsScreenPoint(progressionViewport, pointer, camera);
                lastProgressionPointer = local;
            }
            if (!draggingProgression) return;
            progressionTree.anchoredPosition += local - lastProgressionPointer;
            lastProgressionPointer = local;
        }

        public void TrackProgression(Unity.Entities.World world, DynamicBuffer<PlayerEquipmentSlot> slots,
            DynamicBuffer<ItemDefinitionReference> library)
        {
            var state = world.GetExistingSystemManaged<WorldStateSystem>();
            if (state != null && !state.DiscoveriesReady) return;
            if (discoveryWorld != world)
            {
                discoveryWorld = world;
                discovered.Clear();
                discoveryNotices.Clear();
                discoveryState = state;
                if (state != null)
                    foreach (int id in state.Discoveries)
                        if (System.Array.IndexOf(DiscoveryIds, id) >= 0) discovered.Add(id);
                if (discoveryNotice != null)
                {
                    discoveryNotice.gameObject.SetActive(false);
                    Destroy(discoveryNotice.gameObject);
                    discoveryNotice = null;
                }
            }
            if (state != null && state.HasDiscovery(13) && !discovered.Contains(13))
                RecordDiscovery(13);

            foreach (var slot in slots)
                if (slot.Instance.DefinitionId != 13) RecordDiscovery(slot.Instance.DefinitionId);
            for (int i = 0; i < DiscoveryIds.Length; i++)
                if (discoveryItems[i] == null)
                    ItemDefinitionReference.TryGet(library, DiscoveryIds[i], out discoveryItems[i]);
        }

        private bool DiscoveryVisible(int index)
        {
            if (index is 0 or 2 or 3 or 13 || discovered.Contains(DiscoveryIds[index])) return true;
            int predecessor = index switch
            {
                1 => 4,
                4 or 5 or 14 => 6,
                7 => 9,
                8 => 8,
                9 => 16,
                10 => 21,
                6 => 22,
                11 => 11,
                12 => 17,
                15 => 1,
                16 => 13,
                _ => 0
            };
            return discovered.Contains(predecessor);
        }
        public void ShowProgression(bool visible)
        {
            if (progressionOverlay != null)
            {
                progressionOverlay.gameObject.SetActive(false);
                Destroy(progressionOverlay.gameObject);
                progressionOverlay = null;
            }
            draggingProgression = false;
            System.Array.Clear(discoveryNodes, 0, discoveryNodes.Length);
            if (tooltip != null) tooltip.gameObject.SetActive(false);
            if (!visible) return;
            progressionOverlay = PickerRect("Progression", transform);
            progressionOverlay.anchorMin = Vector2.zero;
            progressionOverlay.anchorMax = Vector2.one;
            progressionOverlay.offsetMin = progressionOverlay.offsetMax = Vector2.zero;
            progressionOverlay.SetAsLastSibling();
            progressionOverlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .65f);

            var panel = PickerRect("Discoveries panel", progressionOverlay);
            panel.anchorMin = new Vector2(.06f, .10f);
            panel.anchorMax = new Vector2(.94f, .90f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            var panelImage = ApplyPickerFrame(panel);
            SetTextRect(PickerText("Discoveries", panel, 32), 400, 45, 24);
            var hint = PickerText("O / Esc  Close", panel, 18).rectTransform;
            hint.anchorMin = hint.anchorMax = new Vector2(.5f, 0);
            hint.anchoredPosition = new Vector2(0, 30);
            hint.sizeDelta = new Vector2(300, 36);

            float right = 352;
            for (int i = 0; i < DiscoveryPositions.Length; i++)
                if (DiscoveryVisible(i)) right = Mathf.Max(right, DiscoveryPositions[i].x);
            float scale = Mathf.Clamp(Mathf.Min((panel.rect.width - 138f) / right,
                (panel.rect.height - 130f) / (DiscoveryVisible(14) ? 542f : 442f)), .2f, 1f);
            progressionViewport = PickerRect("Discovery viewport", panel);
            progressionViewport.anchorMin = Vector2.zero;
            progressionViewport.anchorMax = Vector2.one;
            progressionViewport.offsetMin = new Vector2(12, 58);
            progressionViewport.offsetMax = new Vector2(-12, -72);
            progressionViewport.gameObject.AddComponent<RectMask2D>();
            var tree = PickerRect("Discovery tree", progressionViewport);
            progressionTree = tree;
            tree.localScale = new Vector3(scale, scale, 1);
            tree.anchoredPosition = new Vector2(-right * scale * .5f, (DiscoveryVisible(14) ? 0f : -50f) * scale);
            tree.sizeDelta = Vector2.zero;

            if (DiscoveryVisible(1))
            {
                AddDiscoveryLink(tree, 0, 1);
                AddBranchFork(tree);
                DrawDiscoveryEdge(tree, 1, 4);
                DrawDiscoveryEdge(tree, 1, 5);
                DrawDiscoveryEdge(tree, 1, 14);
            }
            DrawDiscoveryEdge(tree, 2, 7);
            DrawDiscoveryEdge(tree, 3, 8);
            DrawDiscoveryEdge(tree, 5, 9);
            DrawDiscoveryEdge(tree, 9, 10);
            DrawDiscoveryEdge(tree, 10, 6);
            DrawDiscoveryEdge(tree, 8, 11);
            DrawDiscoveryEdge(tree, 11, 12);
            DrawDiscoveryEdge(tree, 12, 15);
            DrawDiscoveryEdge(tree, 6, 16);
            var frame = icons[2].transform.parent.GetComponent<Image>();
            for (int i = 0; i < DiscoveryIds.Length; i++)
            {
                if (!DiscoveryVisible(i)) continue;
                var definition = discoveryItems[i];
                var node = PickerRect("Discovery", tree);
                discoveryNodes[i] = node;
                node.anchoredPosition = DiscoveryPositions[i];
                node.sizeDelta = new Vector2(68, 68);
                AddSlotFrame(node, panelImage, frame);
                node.GetChild(0).GetComponent<Image>().color = DiscoveryColor(i);
                var picture = PickerRect("Item icon", node);
                picture.sizeDelta = new Vector2(48, 48);
                var image = picture.gameObject.AddComponent<Image>();
                image.sprite = definition != null ? definition.Icon : null;
                image.enabled = image.sprite != null;
                image.preserveAspect = true;
                var name = PickerText(definition != null ? definition.DisplayName : "", node, 17).rectTransform;
                name.sizeDelta = new Vector2(154, 25);
                name.anchoredPosition = new Vector2(0, -46);
            }
        }

        private Color DiscoveryColor(int index) => discovered.Contains(DiscoveryIds[index]) ? DiscoveryGold : DiscoveryGray;

        private void DrawDiscoveryEdge(RectTransform tree, int from, int to)
        {
            if (discovered.Contains(DiscoveryIds[from]) && DiscoveryVisible(to))
                AddDiscoveryLink(tree, from, to);
        }
        private void AddDiscoveryLink(RectTransform tree, int from, int to)
        {
            var start = DiscoveryPositions[from];
            var end = DiscoveryPositions[to];
            float junction = (start.x + end.x) * .5f;
            var cornerA = new Vector2(junction, start.y);
            var cornerB = new Vector2(junction, end.y);
            var color = DiscoveryColor(to);
            AddDiscoverySegment(tree, start, cornerA, color);
            AddDiscoverySegment(tree, cornerA, cornerB, color);
            AddDiscoverySegment(tree, cornerB, end, color);
        }

        private void AddBranchFork(RectTransform tree)
        {
            var shard = DiscoveryPositions[1];
            var trunk = new Vector2(264, shard.y);
            var bend = new Vector2(264, 174);
            var fork = new Vector2(304, 174);
            var color = discovered.Contains(9) || discovered.Contains(8) ? DiscoveryGold : DiscoveryGray;
            var trunkColor = color == DiscoveryGold || discovered.Contains(10) || discovered.Contains(16)
                ? DiscoveryGold : DiscoveryGray;
            AddDiscoverySegment(tree, shard, trunk, trunkColor);
            AddDiscoverySegment(tree, trunk, bend, color);
            AddDiscoverySegment(tree, bend, fork, color);
            for (int i = 2; i <= 3; i++)
            {
                var end = DiscoveryPositions[i];
                var corner = new Vector2(fork.x, end.y);
                AddDiscoverySegment(tree, fork, corner, DiscoveryColor(i));
                AddDiscoverySegment(tree, corner, end, DiscoveryColor(i));
            }
        }

        private static void AddDiscoverySegment(RectTransform tree, Vector2 start, Vector2 end, Color color)
        {
            if (start == end) return;
            var line = PickerRect("Discovery connection", tree);
            line.anchoredPosition = (start + end) * .5f;
            line.sizeDelta = new Vector2(Mathf.Abs(end.x - start.x) + 3, Mathf.Abs(end.y - start.y) + 3);
            line.gameObject.AddComponent<Image>().color = color;
        }
    }
}
