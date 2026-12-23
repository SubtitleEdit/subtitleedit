using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Ocr.NOcr;

public class NOcrAddHistoryManager
{
    public List<NOcrAddHistoryItem> Items { get; set; }

    public NOcrAddHistoryManager()
    {
        Items = new List<NOcrAddHistoryItem>();
    }

    public void Add(NOcrChar nOcrChar, NikseBitmap2? previewBitmap, int lineIndex)
    {
        if (nOcrChar == null)
        {
            return;
        }

        var item = new NOcrAddHistoryItem(nOcrChar, previewBitmap, lineIndex);
        Items.Add(item);
    }

    // The OCR loop and inspector share this history. Finish their queued
    // writes before settings compares, backs up or replaces the database.
    internal Task PendingSave { get; private set; } = Task.CompletedTask;

    internal void SaveInBackground(NOcrDb database)
    {
        PendingSave = PendingSave.ContinueWith(_ =>
        {
            try
            {
                database.Save();
            }
            catch (Exception ex)
            {
                Se.LogError(ex, $"Failed to save nOCR database '{database.FileName}'");
            }
        }, TaskScheduler.Default);
    }

    public void Clear()
    {
        Items.Clear();
    }

    public void ClearNotInOcrDb(NOcrDb nOcrDb)
    {
        if (nOcrDb == null)
        {
            return;
        }

        Items.RemoveAll(item => !nOcrDb.OcrCharactersCombined.Contains(item.NOcrChar));
    }


    public void RemoveAt(int index)
    {
        if (index < 0 || index >= Items.Count)
        {
            return;
        }
        Items.RemoveAt(index);
    }

    public void Remove(NOcrChar nOcrChar)
    {
        if (nOcrChar == null)
        {
            return;
        }

        var item = Items.Find(i => i.NOcrChar.Equals(nOcrChar));
        if (item != null)
        {
            Items.Remove(item);
        }
    }
}
