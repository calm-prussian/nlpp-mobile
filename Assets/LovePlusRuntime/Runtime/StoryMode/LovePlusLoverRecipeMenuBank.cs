using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>The observed selector/count/menu of one native FoodDrawProcess.
    /// Borrowers own their VM and text scope; the parent owns this transient bank.</summary>
    public sealed class LovePlusLoverRecipeMenuBank : IDisposable
    {
        private object borrower;
        private uint[] menu;
        private uint? selector;
        //Same native FoodDraw+9e0, not a VM-local model transform.
        private float? tableOffsetY;
        internal float? ReadObservedTableOffset(object owner) { RequireBorrower(owner); return tableOffsetY; }
        internal void WriteTableOffset(object owner, float value) { RequireBorrower(owner); tableOffsetY = value; }
        public bool IsRetired { get; private set; }
        public bool HasGeneratedMenu => !IsRetired && menu != null;

        //A newly represented Home does not prove the native lazy factory made
        //a new Draw instead of borrowing an already existing global.
        public LovePlusLoverRecipeMenuBank() { }

        //Preserve the established process-local adapter's selector default.
        //Its retained recipe history is still unknown until actual567.
        internal LovePlusLoverRecipeMenuBank(uint localSelector) { selector = localSelector; tableOffsetY = 0; }

        internal void Acquire(object owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (IsRetired) throw new ObjectDisposedException(nameof(LovePlusLoverRecipeMenuBank));
            if (borrower != null && !ReferenceEquals(borrower, owner))
                throw new InvalidOperationException("Another Food manager still borrows this Draw's recipe bank.");
            borrower = owner;
        }

        internal void Release(object owner)
        {
            if (ReferenceEquals(borrower, owner)) borrower = null;
        }

        internal void RequireBorrower(object owner)
        {
            if (IsRetired) throw new ObjectDisposedException(nameof(LovePlusLoverRecipeMenuBank));
            if (!ReferenceEquals(borrower, owner))
                throw new InvalidOperationException("Recipe bank belongs to a different or retired Food manager.");
        }

        internal uint ReadSelector(object owner)
        {
            RequireBorrower(owner);
            return selector ?? throw new NotSupportedException("This Draw's menu selector has not been observed.");
        }

        internal void WriteSelector(object owner, uint value)
        {
            RequireBorrower(owner);
            selector = value;
        }

        internal IReadOnlyList<uint> ReadMenu(object owner)
        {
            RequireBorrower(owner);
            if (menu == null)
                throw new NotSupportedException("The retained recipe-menu bank has not been observed for this FoodDrawProcess.");
            return Array.AsReadOnly(menu);
        }

        internal void PublishMenu(object owner, uint[] recipes)
        {
            RequireBorrower(owner);
            menu = recipes ?? throw new ArgumentNullException(nameof(recipes));
        }

        //An unproved scene transition loses observations, not the native
        //equivalent of a known empty bank or a newly constructed selector0.
        public void Invalidate()
        {
            if (IsRetired) throw new ObjectDisposedException(nameof(LovePlusLoverRecipeMenuBank));
            menu = null;
            selector = null;
            tableOffsetY = null;
        }

        public void Dispose()
        {
            if (IsRetired) return;
            IsRetired = true;
            borrower = null;
            menu = null;
            selector = null;
            tableOffsetY = null;
        }
    }
}
