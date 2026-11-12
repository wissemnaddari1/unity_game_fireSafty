using System;
using System.Collections.Generic;

namespace Project.Core
{
    /// <summary>
    /// Allocation-free (after prewarm) generic object pool. Used by fire sources, smoke puffs,
    /// decals and audio voices so nothing is instantiated during gameplay.
    /// </summary>
    public sealed class Pool<T> where T : class
    {
        readonly Stack<T> _free;
        readonly Func<T> _create;
        readonly Action<T> _onGet;
        readonly Action<T> _onRelease;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        readonly HashSet<T> _freeSet = new HashSet<T>();
#endif

        public int CountAll { get; private set; }
        public int CountInactive => _free.Count;
        public int CountActive => CountAll - _free.Count;

        public Pool(Func<T> create, Action<T> onGet = null, Action<T> onRelease = null, int prewarm = 0)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            _onGet = onGet;
            _onRelease = onRelease;
            _free = new Stack<T>(Math.Max(4, prewarm));
            for (int i = 0; i < prewarm; i++)
            {
                T item = _create();
                CountAll++;
                _onRelease?.Invoke(item);
                Push(item);
            }
        }

        public T Get()
        {
            T item;
            if (_free.Count > 0)
            {
                item = _free.Pop();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _freeSet.Remove(item);
#endif
            }
            else
            {
                item = _create();
                CountAll++;
            }
            _onGet?.Invoke(item);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_freeSet.Contains(item))
                throw new InvalidOperationException("Pool: item released twice.");
#endif
            _onRelease?.Invoke(item);
            Push(item);
        }

        void Push(T item)
        {
            _free.Push(item);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _freeSet.Add(item);
#endif
        }
    }
}
