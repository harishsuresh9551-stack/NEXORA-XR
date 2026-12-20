using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    [Serializable]
    public sealed class NoteItemData
    {
        public string id;
        public string title;
        public string body;
        public string updatedAt;
    }

    [Serializable]
    public sealed class NotesCollectionData
    {
        public List<NoteItemData> notes = new List<NoteItemData>();
    }

    public sealed class NotesStore
    {
        private readonly NotesCollectionData _data = new NotesCollectionData();
        public IReadOnlyList<NoteItemData> Notes => _data.notes;

        public NoteItemData AddNote(string title, string body)
        {
            var note = new NoteItemData
            {
                id = Guid.NewGuid().ToString("N"),
                title = string.IsNullOrWhiteSpace(title) ? "Untitled Note" : title.Trim(),
                body = body ?? string.Empty,
                updatedAt = DateTime.Now.ToString("MMM dd, HH:mm")
            };
            _data.notes.Insert(0, note);
            return note;
        }

        public void UpdateNote(int index, string title, string body)
        {
            if (index < 0 || index >= _data.notes.Count) return;
            _data.notes[index].title = string.IsNullOrWhiteSpace(title) ? "Untitled Note" : title.Trim();
            _data.notes[index].body = body ?? string.Empty;
            _data.notes[index].updatedAt = DateTime.Now.ToString("MMM dd, HH:mm");
        }

        public bool RemoveNoteAt(int index)
        {
            if (index < 0 || index >= _data.notes.Count) return false;
            _data.notes.RemoveAt(index);
            return true;
        }

        public string ToJson() => JsonUtility.ToJson(_data, true);

        public void LoadFromJson(string json)
        {
            _data.notes.Clear();
            if (string.IsNullOrWhiteSpace(json)) return;
            var parsed = JsonUtility.FromJson<NotesCollectionData>(json);
            if (parsed != null && parsed.notes != null)
            {
                _data.notes.AddRange(parsed.notes);
            }
        }
    }

    /// <summary>
    /// Functional spatial Notes application with persistent local JSON storage and multi-note management.
    /// </summary>
    public sealed class NotesApp : MonoBehaviour
    {
        private readonly NotesStore _store = new NotesStore();
        private readonly List<GameObject> _sidebarButtons = new List<GameObject>();

        private Transform _sidebarContent;
        private TMP_InputField _searchInput;
        private TMP_InputField _titleInput;
        private TMP_InputField _bodyInput;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private string _searchFilter = string.Empty;
        private TextMeshProUGUI _statusText;
        private UnityEngine.UI.Image _deleteBtnImg;
        private TextMeshProUGUI _deleteBtnLabel;
        private float _deleteArmTimer;
        private bool _deleteConfirmArmed;
        private string _storagePath;
        private int _selectedIndex;
        private bool _suppressInputEvents;

        public NotesStore Store => _store;
        public TMP_InputField BodyInputField => _bodyInput;
        private Action<TMP_InputField> _onRequestKeyboard;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio, Action<TMP_InputField> onRequestKeyboard = null)
        {
            _onRequestKeyboard = onRequestKeyboard;
            _sprites = sprites;
            _audio = audio;
            _storagePath = Path.Combine(Application.persistentDataPath, "nexora_notes.json");
            LoadPersistedNotes();

            // Left Sidebar List (32% width)
            var sideCard = WindowChromeFactory.CreateUIObject("NotesSidebar", contentRoot);
            var sideRect = sideCard.GetComponent<RectTransform>();
            sideRect.anchorMin = new Vector2(0f, 0f);
            sideRect.anchorMax = new Vector2(0.34f, 1f);
            sideRect.offsetMin = new Vector2(4f, 4f);
            sideRect.offsetMax = new Vector2(-4f, -4f);
            var sideBg = sideCard.AddComponent<UnityEngine.UI.Image>();
            sideBg.sprite = sprites.GlassPanel;
            sideBg.type = UnityEngine.UI.Image.Type.Sliced;
            sideBg.color = NexoraTheme.GlassSurfaceCard;

            var topRow = WindowChromeFactory.CreateUIObject("SidebarHeader", sideCard.transform);
            var topRect = topRow.GetComponent<RectTransform>();
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.offsetMin = new Vector2(8f, -48f);
            topRect.offsetMax = new Vector2(-8f, -8f);
            var th = topRow.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 6f;
            th.childControlWidth = true;
            th.childControlHeight = true;
            th.childForceExpandWidth = true;
            th.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(topRow.transform, sprites, audio, "NewNoteBtn", "+ New", new Color(0.16f, 0.56f, 0.78f, 0.92f), 14, () =>
            {
                DisarmDeleteConfirm();
                _store.AddNote($"Spatial Note {_store.Notes.Count + 1}", "");
                _selectedIndex = 0;
                SaveNotes("Created new note");
                RefreshListAndEditor(sprites, audio);
            });
            var delBtn = WindowChromeFactory.CreateGlassButton(topRow.transform, sprites, audio, "DeleteNoteBtn", "Delete", new Color(0.55f, 0.18f, 0.24f, 0.85f), 14, () =>
            {
                if (_store.Notes.Count == 0) return;
                if (!_deleteConfirmArmed)
                {
                    ArmDeleteConfirm();
                    return;
                }
                DisarmDeleteConfirm();
                _store.RemoveNoteAt(_selectedIndex);
                if (_store.Notes.Count == 0)
                {
                    _store.AddNote("Quick Spatial Note", "");
                }
                _selectedIndex = Mathf.Clamp(_selectedIndex, 0, _store.Notes.Count - 1);
                SaveNotes("Note deleted");
                RefreshListAndEditor(sprites, audio);
            }, singleLineAutoSize: true);
            _deleteBtnImg = delBtn.GetComponent<UnityEngine.UI.Image>();
            _deleteBtnLabel = delBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Search Notes Bar
            _searchInput = CreateInputField(sideCard.transform, sprites, "SearchInput", "Filter notes...", 13, FontStyles.Normal, singleLine: true);
            var srchRect = _searchInput.GetComponent<RectTransform>();
            srchRect.anchorMin = new Vector2(0f, 1f);
            srchRect.anchorMax = new Vector2(1f, 1f);
            srchRect.pivot = new Vector2(0.5f, 1f);
            srchRect.offsetMin = new Vector2(8f, -86f);
            srchRect.offsetMax = new Vector2(-8f, -54f);
            _searchInput.onValueChanged.AddListener(q =>
            {
                _searchFilter = q ?? string.Empty;
                RefreshListAndEditor(_sprites, _audio);
            });

            // ScrollView (ScrollRect -> Viewport (Image + RectMask2D) -> Content (VerticalLayoutGroup + ContentSizeFitter))
            var scrollGo = WindowChromeFactory.CreateUIObject("NotesScrollView", sideCard.transform);
            WindowChromeFactory.StretchFull(scrollGo, new Vector2(8f, 8f), new Vector2(-8f, -92f));
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.scrollSensitivity = 28f;

            var viewportGo = WindowChromeFactory.CreateUIObject("Viewport", scrollGo.transform);
            WindowChromeFactory.StretchFull(viewportGo, Vector2.zero, Vector2.zero);
            var vpImg = viewportGo.AddComponent<UnityEngine.UI.Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            viewportGo.AddComponent<RectMask2D>();
            scroll.viewport = viewportGo.GetComponent<RectTransform>();

            var contentGo = WindowChromeFactory.CreateUIObject("NotesListContent", viewportGo.transform);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 0f);

            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(2, 2, 2, 2);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.content = contentRt;
            _sidebarContent = contentGo.transform;

            // Right Editor Pane (66% width)
            var editorCard = WindowChromeFactory.CreateUIObject("EditorPane", contentRoot);
            var edRect = editorCard.GetComponent<RectTransform>();
            edRect.anchorMin = new Vector2(0.35f, 0f);
            edRect.anchorMax = new Vector2(1f, 1f);
            edRect.offsetMin = new Vector2(4f, 4f);
            edRect.offsetMax = new Vector2(-4f, -4f);
            var edBg = editorCard.AddComponent<UnityEngine.UI.Image>();
            edBg.sprite = sprites.GlassPanel;
            edBg.type = UnityEngine.UI.Image.Type.Sliced;
            edBg.color = NexoraTheme.GlassSurfaceCard;

            _titleInput = CreateInputField(editorCard.transform, sprites, "TitleInput", "Note title...", 20, FontStyles.Bold, singleLine: true);
            var tRect = _titleInput.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.offsetMin = new Vector2(12f, -60f);
            tRect.offsetMax = new Vector2(-12f, -12f);

            _bodyInput = CreateInputField(editorCard.transform, sprites, "BodyInput", "Tap here to type your spatial notes...", 16, FontStyles.Normal, singleLine: false);
            var bRect = _bodyInput.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 0f);
            bRect.anchorMax = new Vector2(1f, 1f);
            bRect.offsetMin = new Vector2(12f, 44f);
            bRect.offsetMax = new Vector2(-12f, -68f);

            _titleInput.onValueChanged.AddListener(_ => OnEditorChanged());
            _bodyInput.onValueChanged.AddListener(_ => OnEditorChanged());

            _statusText = WindowChromeFactory.CreateTMP("SaveStatus", editorCard.transform, "Saved locally", 12, FontStyles.Normal, NexoraTheme.AccentEmerald, TextAlignmentOptions.MidlineLeft);
            var stRect = _statusText.rectTransform;
            stRect.anchorMin = new Vector2(0f, 0f);
            stRect.anchorMax = new Vector2(1f, 0f);
            stRect.pivot = new Vector2(0.5f, 0f);
            stRect.offsetMin = new Vector2(14f, 8f);
            stRect.offsetMax = new Vector2(-84f, 36f);
            _statusText.raycastTarget = false;

            var kbBtn = WindowChromeFactory.CreateGlassButton(editorCard.transform, sprites, audio, "NotesKbBtn", "KB", new Color(0.16f, 0.42f, 0.68f, 0.92f), 12, () => _onRequestKeyboard?.Invoke(_bodyInput));
            var kRt = kbBtn.GetComponent<RectTransform>();
            kRt.anchorMin = new Vector2(1f, 0f); kRt.anchorMax = new Vector2(1f, 0f); kRt.pivot = new Vector2(1f, 0f);
            kRt.anchoredPosition = new Vector2(-12f, 6f); kRt.sizeDelta = new Vector2(64f, 30f);

            RefreshListAndEditor(sprites, audio);
        }

        private void Update()
        {
            if (_deleteConfirmArmed)
            {
                _deleteArmTimer -= Time.unscaledDeltaTime;
                if (_deleteArmTimer <= 0f)
                {
                    DisarmDeleteConfirm();
                    if (_statusText != null) _statusText.text = "Delete cancelled";
                }
            }
        }

        private void ArmDeleteConfirm()
        {
            _deleteConfirmArmed = true;
            _deleteArmTimer = 3.0f;
            if (_deleteBtnLabel != null) _deleteBtnLabel.text = "Confirm?";
            if (_deleteBtnImg != null) _deleteBtnImg.color = new Color(0.78f, 0.42f, 0.12f, 0.94f);
            if (_statusText != null) _statusText.text = "Tap Confirm? within 3s to delete";
        }

        private void DisarmDeleteConfirm()
        {
            _deleteConfirmArmed = false;
            _deleteArmTimer = 0f;
            if (_deleteBtnLabel != null) _deleteBtnLabel.text = "Delete";
            if (_deleteBtnImg != null) _deleteBtnImg.color = new Color(0.55f, 0.18f, 0.24f, 0.85f);
        }

        private void OnEditorChanged()
        {
            if (_suppressInputEvents || _store.Notes.Count == 0) return;
            _store.UpdateNote(_selectedIndex, _titleInput.text, _bodyInput.text);
            SaveNotes($"Saved · {DateTime.Now:HH:mm:ss}");
            if (_selectedIndex < _sidebarButtons.Count)
            {
                var label = _sidebarButtons[_selectedIndex].GetComponentInChildren<TextMeshProUGUI>();
                if (label != null) label.text = _store.Notes[_selectedIndex].title;
            }
        }

        private void RefreshListAndEditor(ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            foreach (var go in _sidebarButtons)
            {
                if (go != null) Destroy(go);
            }
            _sidebarButtons.Clear();

            for (int i = 0; i < _store.Notes.Count; i++)
            {
                int idx = i;
                var note = _store.Notes[i];
                if (!string.IsNullOrWhiteSpace(_searchFilter))
                {
                    bool hitTitle = !string.IsNullOrEmpty(note.title) && note.title.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hitBody = !string.IsNullOrEmpty(note.body) && note.body.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hitTitle && !hitBody) continue;
                }
                Color col = idx == _selectedIndex ? new Color(0.18f, 0.42f, 0.68f, 0.92f) : NexoraTheme.ButtonNormal;
                var btn = WindowChromeFactory.CreateGlassButton(_sidebarContent, sprites, audio, $"NoteRow_{i}", note.title, col, 13, () =>
                {
                    DisarmDeleteConfirm();
                    _selectedIndex = idx;
                    RefreshListAndEditor(sprites, audio);
                });
                btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
                _sidebarButtons.Add(btn.gameObject);
            }

            if (_store.Notes.Count > 0)
            {
                var active = _store.Notes[_selectedIndex];
                _suppressInputEvents = true;
                _titleInput.SetTextWithoutNotify(active.title);
                _bodyInput.SetTextWithoutNotify(active.body);
                _suppressInputEvents = false;
            }
        }

        private void LoadPersistedNotes()
        {
            try
            {
                if (!string.IsNullOrEmpty(_storagePath) && File.Exists(_storagePath))
                {
                    _store.LoadFromJson(File.ReadAllText(_storagePath));
                }
            }
            catch (Exception)
            {
                // Keep clean starter note on corrupt/unreadable storage
            }

            if (_store.Notes.Count == 0)
            {
                _store.AddNote(
                    "Welcome to NEXORA XR",
                    "Spatial Computing Workspace on Android ARCore.\n\n• Drag windows by their top bar or bottom pill.\n• Two-finger pinch any window to zoom.\n• Tap Rotate, Min, or Close on window chrome.");
                _store.AddNote("Project Checklist", "• 6DoF Room Anchors\n• Local Media Playback\n• Live FPS Diagnostics");
                SaveNotes("Ready");
            }
        }

        private void SaveNotes(string status)
        {
            try
            {
                if (!string.IsNullOrEmpty(_storagePath))
                {
                    File.WriteAllText(_storagePath, _store.ToJson());
                }
                if (_statusText != null) _statusText.text = status;
            }
            catch (Exception)
            {
                if (_statusText != null) _statusText.text = "Memory-only (disk unavailable)";
            }
        }

        private static TMP_InputField CreateInputField(
            Transform parent,
            ProceduralGlassSprites sprites,
            string name,
            string placeholderText,
            float fontSize,
            FontStyles style,
            bool singleLine)
        {
            var root = WindowChromeFactory.CreateUIObject(name, parent);
            var bg = root.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.11f, 0.85f);

            var viewport = WindowChromeFactory.CreateUIObject("Text Area", root.transform);
            WindowChromeFactory.StretchFull(viewport, new Vector2(12f, 8f), new Vector2(-12f, -8f));
            viewport.AddComponent<RectMask2D>();

            var phTmp = WindowChromeFactory.CreateTMP("Placeholder", viewport.transform, placeholderText, fontSize, FontStyles.Italic, NexoraTheme.TextMuted, singleLine ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(phTmp.gameObject, Vector2.zero, Vector2.zero);

            var textTmp = WindowChromeFactory.CreateTMP("Text", viewport.transform, string.Empty, fontSize, style, NexoraTheme.TextPrimary, singleLine ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(textTmp.gameObject, Vector2.zero, Vector2.zero);

            var input = root.AddComponent<TMP_InputField>();
            input.textViewport = viewport.GetComponent<RectTransform>();
            input.textComponent = textTmp;
            input.placeholder = phTmp;
            input.lineType = singleLine ? TMP_InputField.LineType.SingleLine : TMP_InputField.LineType.MultiLineNewline;
            input.caretColor = NexoraTheme.AccentCyan;
            input.selectionColor = new Color(NexoraTheme.AccentCyan.r, NexoraTheme.AccentCyan.g, NexoraTheme.AccentCyan.b, 0.28f);
            return input;
        }
    }
}
