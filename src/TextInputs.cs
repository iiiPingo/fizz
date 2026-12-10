using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Fizz
{
    /// <summary>
    /// Makes every Fizz text box behave like a modern editor: Ctrl+Backspace / Ctrl+Delete remove a word (no box
    /// character, no beep), Ctrl+A selects all, and Ctrl+Z / Ctrl+Y undo and redo many steps.
    /// </summary>
    internal static class TextInputs
    {
        sealed class State
        {
            public TextUndoHistory History;
            public bool Applying;
            public DateTime LastEditUtc = DateTime.MinValue;
            public string LastText = "";
        }

        static readonly ConditionalWeakTable<TextBox, State> States = new ConditionalWeakTable<TextBox, State>();
        static readonly ConditionalWeakTable<Control, object> Watched = new ConditionalWeakTable<Control, object>();

        public static void Attach(TextBox t)
        {
            if (t == null) return;
            State st;
            if (States.TryGetValue(t, out st)) return;
            st = new State { History = new TextUndoHistory(t.Text ?? ""), LastText = t.Text ?? "" };
            States.Add(t, st);
            t.KeyDown += (s, e) => OnKeyDown(t, st, e);
            t.KeyPress += (s, e) => { if (e.KeyChar == '\x7f' || ((ModifierKeys() & Keys.Control) != 0 && (e.KeyChar == '\x1a' || e.KeyChar == '\x19' || e.KeyChar == '\x01'))) e.Handled = true; };
            t.TextChanged += (s, e) => OnTextChanged(t, st);
        }

        static Keys ModifierKeys() { return Control.ModifierKeys; }

        public static void AttachAll(Control root)
        {
            if (root == null) return;
            var tb = root as TextBox;
            if (tb != null) Attach(tb);
            object dummy;
            if (!Watched.TryGetValue(root, out dummy))
            {
                Watched.Add(root, new object());
                root.ControlAdded += (s, e) => AttachAll(e.Control);
            }
            foreach (Control c in root.Controls) AttachAll(c);
        }

        static void Apply(TextBox t, State st, string text, int caret, bool record)
        {
            st.Applying = true;
            try
            {
                t.Text = text;
                t.SelectionStart = Math.Max(0, Math.Min(caret, text.Length));
                t.SelectionLength = 0;
            }
            finally { st.Applying = false; }
            st.LastText = text;
            if (record) st.History.Record(text, t.SelectionStart, true);
        }

        static void OnKeyDown(TextBox t, State st, KeyEventArgs e)
        {
            Keys code = e.KeyCode, mods = e.Modifiers;
            bool ctrl = mods == Keys.Control, ctrlShift = mods == (Keys.Control | Keys.Shift);
            if (ctrl && code == Keys.A) { t.SelectAll(); Swallow(e); return; }
            if ((ctrl && code == Keys.Z))
            {
                string text; int caret;
                if (!t.ReadOnly && st.History.Undo(out text, out caret)) Apply(t, st, text, caret, false);
                Swallow(e); return;
            }
            if ((ctrl && code == Keys.Y) || (ctrlShift && code == Keys.Z))
            {
                string text; int caret;
                if (!t.ReadOnly && st.History.Redo(out text, out caret)) Apply(t, st, text, caret, false);
                Swallow(e); return;
            }
            if (ctrl && (code == Keys.Back || code == Keys.Delete))
            {
                Swallow(e);
                if (t.ReadOnly) return;
                string cur = t.Text ?? "";
                int caret;
                string next;
                if (t.SelectionLength > 0)
                {
                    caret = t.SelectionStart;
                    next = cur.Remove(caret, Math.Min(t.SelectionLength, cur.Length - caret));
                }
                else if (code == Keys.Back) next = DeletePrevWord(cur, t.SelectionStart, out caret);
                else next = DeleteNextWord(cur, t.SelectionStart, out caret);
                if (next != cur) Apply(t, st, next, caret, true);
            }
        }

        static void Swallow(KeyEventArgs e) { e.Handled = true; e.SuppressKeyPress = true; }

        static void OnTextChanged(TextBox t, State st)
        {
            if (st.Applying) return;
            string text = t.Text ?? "";
            string prev = st.LastText ?? "";
            DateTime now = DateTime.UtcNow;
            bool force = (now - st.LastEditUtc).TotalSeconds > 1.0   // a pause
                         || text.Length < prev.Length                   // a deletion
                         || text.Length - prev.Length > 1;              // a paste
            if (!force && text.Length > 0)
            {
                int c = Math.Max(0, Math.Min(t.SelectionStart, text.Length)) - 1;
                if (c >= 0 && !IsWordChar(text[c])) force = true;      // word boundary
            }
            st.History.Record(text, t.SelectionStart, force);
            st.LastText = text;
            st.LastEditUtc = now;
        }

        // ---------- pure word helpers ----------

        static bool IsWordChar(char c) { return char.IsLetterOrDigit(c) || c == '_'; }
        static int Cls(char c) { return char.IsWhiteSpace(c) ? 0 : IsWordChar(c) ? 1 : 2; }

        public static int PrevWordStart(string text, int caret)
        {
            text = text ?? "";
            int i = Math.Max(0, Math.Min(caret, text.Length));
            while (i > 0 && Cls(text[i - 1]) == 0) i--;
            if (i > 0)
            {
                int c = Cls(text[i - 1]);
                while (i > 0 && Cls(text[i - 1]) == c) i--;
            }
            return i;
        }

        public static int NextWordEnd(string text, int caret)
        {
            text = text ?? "";
            int n = text.Length, i = Math.Max(0, Math.Min(caret, n));
            while (i < n && Cls(text[i]) == 0) i++;
            if (i < n)
            {
                int c = Cls(text[i]);
                while (i < n && Cls(text[i]) == c) i++;
            }
            return i;
        }

        public static string DeletePrevWord(string text, int caret, out int newCaret)
        {
            text = text ?? "";
            caret = Math.Max(0, Math.Min(caret, text.Length));
            int start = PrevWordStart(text, caret);
            newCaret = start;
            return text.Remove(start, caret - start);
        }

        public static string DeleteNextWord(string text, int caret, out int newCaret)
        {
            text = text ?? "";
            caret = Math.Max(0, Math.Min(caret, text.Length));
            int end = NextWordEnd(text, caret);
            newCaret = caret;
            return text.Remove(caret, end - caret);
        }
    }

    /// <summary>Bounded multi-step undo/redo for a text box. Typing bursts share one step.</summary>
    internal sealed class TextUndoHistory
    {
        struct Entry { public string Text; public int Caret; }
        readonly List<Entry> entries = new List<Entry>();
        readonly int capacity;
        int index;
        bool openBurst;

        public TextUndoHistory(string initial, int capacity = 100)
        {
            this.capacity = Math.Max(2, capacity);
            entries.Add(new Entry { Text = initial ?? "", Caret = (initial ?? "").Length });
        }

        public bool CanUndo { get { return index > 0; } }
        public bool CanRedo { get { return index < entries.Count - 1; } }

        public void Record(string text, int caret, bool forceNewStep)
        {
            text = text ?? "";
            if (entries[index].Text == text) { entries[index] = new Entry { Text = text, Caret = caret }; return; }
            if (index < entries.Count - 1) { entries.RemoveRange(index + 1, entries.Count - index - 1); openBurst = false; }
            if (!forceNewStep && openBurst && index > 0)
            {
                entries[index] = new Entry { Text = text, Caret = caret };
                return;
            }
            entries.Add(new Entry { Text = text, Caret = caret });
            index = entries.Count - 1;
            openBurst = !forceNewStep;
            while (entries.Count > capacity) { entries.RemoveAt(0); index--; }
        }

        public bool Undo(out string text, out int caret)
        {
            openBurst = false;
            if (index == 0) { text = null; caret = 0; return false; }
            index--;
            text = entries[index].Text; caret = entries[index].Caret;
            return true;
        }

        public bool Redo(out string text, out int caret)
        {
            openBurst = false;
            if (index >= entries.Count - 1) { text = null; caret = 0; return false; }
            index++;
            text = entries[index].Text; caret = entries[index].Caret;
            return true;
        }
    }
}
