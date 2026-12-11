using System;
using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Presentation
{
    // Centralizes modal ownership stack and prioritized Escape key routing.
    // Owned by BattleBootstrap; keeps modal/Escape logic isolated from session orchestration.
    internal sealed class ModalEscapeRouter
    {
        private sealed class EscapeHandlerEntry
        {
            public object Owner;
            public int Priority;
            public bool HandleInMenu;
            public Func<bool> Handler;
        }

        private readonly List<object> _modalOwners = new List<object>();
        private readonly List<EscapeHandlerEntry> _escapeHandlers = new List<EscapeHandlerEntry>();
        private int _escapeFrame = -1;

        public bool UiModalOpen => _modalOwners.Count > 0;
        public int ModalDepth => _modalOwners.Count;
        public object TopModal => _modalOwners.Count == 0 ? null : _modalOwners[_modalOwners.Count - 1];
        public bool EscapeConsumedThisFrame => _escapeFrame == Time.frameCount;

        public void RegisterModal(object owner)
        {
            if (owner == null || _modalOwners.Contains(owner)) return;
            _modalOwners.Add(owner);
        }

        public void UnregisterModal(object owner)
        {
            if (owner != null) _modalOwners.Remove(owner);
        }

        public bool IsModalOwner(object owner) => owner != null && _modalOwners.Contains(owner);
        public bool IsTopModal(object owner) => owner != null && ReferenceEquals(TopModal, owner);
        public void ClearModals() => _modalOwners.Clear();

        public void RegisterEscapeHandler(object owner, int priority, Func<bool> handler, bool handleInMenu)
        {
            if (owner == null || handler == null) return;
            UnregisterEscapeHandler(owner);
            var entry = new EscapeHandlerEntry
            {
                Owner = owner,
                Priority = priority,
                Handler = handler,
                HandleInMenu = handleInMenu,
            };
            int index = 0;
            while (index < _escapeHandlers.Count && _escapeHandlers[index].Priority >= priority) index++;
            _escapeHandlers.Insert(index, entry);
        }

        public void UnregisterEscapeHandler(object owner)
        {
            if (owner == null) return;
            for (int i = _escapeHandlers.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_escapeHandlers[i].Owner, owner)) _escapeHandlers.RemoveAt(i);
        }

        public void MarkEscapeConsumedThisFrame() => _escapeFrame = Time.frameCount;

        public bool TryResolveEscape(bool menuVisible, bool hasFlow)
        {
            if (EscapeConsumedThisFrame) return false;
            if (!menuVisible && !hasFlow) return false;

            bool modalOpen = UiModalOpen;
            object topModal = TopModal;
            for (int i = 0; i < _escapeHandlers.Count; i++)
            {
                EscapeHandlerEntry entry = _escapeHandlers[i];
                if (menuVisible && !entry.HandleInMenu) continue;
                if (modalOpen && !ReferenceEquals(entry.Owner, topModal)) continue;
                if (!entry.Handler()) continue;
                _escapeFrame = Time.frameCount;
                return true;
            }
            return false;
        }
    }
}
