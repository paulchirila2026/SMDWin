using System;
using System.Collections.Generic;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// A list of handlers for a static event where handlers on WPF elements (controls) are held WEAKLY: a control that WPF
    /// detached without raising Unloaded is freed instead of being kept alive by the static event (S174 — the cause of the
    /// slowdown after hours). Handlers on anything else (windows, lambdas, static methods) are held normally.
    /// </summary>
    public sealed class WeakActions
    {
        private sealed class Sub
        {
            private readonly Action? _strong;
            private readonly WeakReference? _target;
            private readonly System.Reflection.MethodInfo _method;
            public Sub(Action a)
            {
                _method = a.Method;
                if (a.Target is System.Windows.DependencyObject && a.Target is not System.Windows.Window) _target = new WeakReference(a.Target);
                else _strong = a;
            }
            public bool Alive => _strong != null || _target!.IsAlive;
            public string Who => (_strong?.Target ?? _target?.Target)?.GetType().Name ?? _method.DeclaringType?.Name ?? "?";
            public bool Is(Action a) => _method == a.Method && (_strong != null ? ReferenceEquals(_strong.Target, a.Target) : ReferenceEquals(_target!.Target, a.Target));
            public Action? Get()
            {
                if (_strong != null) return _strong;
                var t = _target!.Target;
                return t == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), t, _method);
            }
        }

        private readonly List<Sub> _subs = new();

        public void Add(Action? a) { if (a == null) return; lock (_subs) { Prune(); _subs.Add(new Sub(a)); } }

        public void Remove(Action? a)
        {
            if (a == null) return;
            lock (_subs) for (int k = _subs.Count - 1; k >= 0; k--) if (_subs[k].Is(a)) { _subs.RemoveAt(k); break; }
        }

        private void Prune() { for (int k = _subs.Count - 1; k >= 0; k--) if (!_subs[k].Alive) _subs.RemoveAt(k); }

        public int Count { get { lock (_subs) { Prune(); return _subs.Count; } } }

        public string Summary(int top = 6)
        {
            lock (_subs) { Prune(); return string.Join(", ", _subs.GroupBy(x => x.Who).OrderByDescending(g => g.Count()).Take(top).Select(g => $"{g.Key} {g.Count()}")); }
        }

        /// <summary>The live handlers, to call outside the lock.</summary>
        public List<Action> Snapshot()
        {
            List<Sub> copy;
            lock (_subs) { Prune(); copy = new List<Sub>(_subs); }
            var r = new List<Action>(copy.Count);
            foreach (var s in copy) if (s.Get() is { } a) r.Add(a);
            return r;
        }

        /// <summary>Calls each handler; one that throws does not stop the rest.</summary>
        public void Invoke()
        {
            foreach (var a in Snapshot())
                try { a(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
        }
    }
}
