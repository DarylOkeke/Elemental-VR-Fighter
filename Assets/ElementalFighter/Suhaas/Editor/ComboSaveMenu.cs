using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Tools > Suhaas > save file helpers (open folder, delete, log).</summary>
public static class ComboSaveMenu
{
    [MenuItem("Tools/Suhaas/Open save folder")]
    private static void OpenFolder()
    {
        Directory.CreateDirectory(ComboSave.Dir);
        EditorUtility.RevealInFinder(File.Exists(ComboSave.FilePath) ? ComboSave.FilePath : ComboSave.Dir + "/");
    }

    [MenuItem("Tools/Suhaas/Delete save file")]
    private static void DeleteSave()
    {
        if (!EditorUtility.DisplayDialog("Delete save file", "Delete the combo save (and its .bak / .tmp / .corrupt) in\n" + ComboSave.Dir + " ?", "Delete", "Cancel")) return;
        ComboSave.DeleteFiles();
        Debug.Log("[ComboSave] Deleted the save files in " + ComboSave.Dir + ". (Not in Play mode? PlayerPrefs migration may run again from old EVF.combo.* keys.)");
    }

    [MenuItem("Tools/Suhaas/Log save file")]
    private static void LogSave()
    {
        string p = ComboSave.FilePath;
        if (!File.Exists(p)) { Debug.Log("[ComboSave] No save file at " + p); return; }
        Debug.Log("[ComboSave] " + p + "\n" + File.ReadAllText(p));
    }
}
