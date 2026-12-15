using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert;

internal sealed class BatchFileCollection : ObservableCollection<BatchConvertItem>
{
    // The grid can be sorted independently of the unfiltered list. Keep both orders
    // and select the row at the first visible gap, or the last survivor.
    internal BatchConvertItem? RemoveSelection(List<BatchConvertItem> all, List<BatchConvertItem> selected)
    {
        if (selected.Count == 1)
        {
            var index = IndexOf(selected[0]);
            all.Remove(selected[0]);
            if (index < 0)
            {
                return null;
            }

            RemoveAt(index);
            return AtGap(index);
        }

        CheckReentrancy();
        var removed = new HashSet<BatchConvertItem>(selected);
        all.RemoveAll(removed.Contains);
        var first = 0;
        while (first < Count && !removed.Contains(this[first]))
        {
            first++;
        }

        if (first == Count)
        {
            return null;
        }

        // Compact in place without sending a grid update for every removed row.
        var write = first;
        for (var read = first + 1; read < Count; read++)
        {
            if (!removed.Contains(Items[read]))
            {
                Items[write++] = Items[read];
            }
        }

        while (Count > write)
        {
            Items.RemoveAt(Count - 1);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        return AtGap(first);
    }

    private BatchConvertItem? AtGap(int index) => Count == 0 ? null : this[System.Math.Min(index, Count - 1)];
}
