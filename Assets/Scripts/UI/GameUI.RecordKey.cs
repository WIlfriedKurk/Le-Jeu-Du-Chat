using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Page « Clé de transfert » (depuis Classements) : copier la clé de ce PC,
/// ou coller une clé pour reprendre ses records (et son personnage) sur un autre PC.
/// </summary>
public partial class GameUI
{
    Label recordKeyLabel, recordKeyCopied, recordKeyResult;
    TextField recordKeyField;
    Toggle recordKeyLook;
    float recordKeyCopiedAt = -10f;

    VisualElement BuildRecordKeyPage()
    {
        var page = V("screen-center");
        var p = V("panel panel-wide");
        page.Add(p);
        p.Add(L("Clé de transfert", "h1"));
        var intro = L("Ta clé contient tes records de parcours et ton personnage. Recopie-la sur un autre PC : tes records y reviennent et partent au classement mondial.", "muted");
        intro.style.whiteSpace = WhiteSpace.Normal;
        p.Add(intro);

        p.Add(L("TA CLÉ", "h2"));
        recordKeyLabel = L("", "record-key");
        p.Add(recordKeyLabel);
        var copyRow = V("row");
        copyRow.style.alignItems = Align.Center;
        copyRow.style.marginTop = 10;
        copyRow.Add(B("Copier la clé", () =>
        {
            GUIUtility.systemCopyBuffer = recordKeyLabel.text;
            recordKeyCopiedAt = Time.unscaledTime;
        }, "btn-small btn-primary"));
        recordKeyCopied = L("", "muted");
        recordKeyCopied.style.marginLeft = 14;
        copyRow.Add(recordKeyCopied);
        p.Add(copyRow);

        p.Add(L("UTILISER UNE CLÉ", "h2"));
        recordKeyField = new TextField { maxLength = 60, value = "" };
        recordKeyField.AddToClassList("field");
        recordKeyField.AddToClassList("record-key-field");
        p.Add(recordKeyField);
        var useRow = V("row");
        useRow.style.alignItems = Align.Center;
        useRow.style.marginTop = 10;
        useRow.Add(B("Coller", () => recordKeyField.value = GUIUtility.systemCopyBuffer ?? "", "btn-small"));
        recordKeyLook = new Toggle("Reprendre aussi le personnage") { value = true };
        recordKeyLook.AddToClassList("record-key-toggle");
        recordKeyLook.style.marginLeft = 14;
        useRow.Add(recordKeyLook);
        var apply = B("Utiliser la clé", ApplyRecordKey, "btn-small btn-primary");
        apply.style.marginLeft = 14;
        useRow.Add(apply);
        p.Add(useRow);
        recordKeyResult = L("", "record-key-result");
        recordKeyResult.style.whiteSpace = WhiteSpace.Normal;
        p.Add(recordKeyResult);

        menuRefreshers.Add(() =>
        {
            if (current != MenuPage.RecordKey) return;
            string k = RecordKey.Make(manager.PlayerLook.Pack());
            if (recordKeyLabel.text != k) recordKeyLabel.text = k;
            string c = Time.unscaledTime - recordKeyCopiedAt < 2.5f ? "Copiée !" : "";
            if (recordKeyCopied.text != c) recordKeyCopied.text = c;
        });

        p.Add(Footer(B("Retour", () => Go(MenuPage.Leaderboards), "btn-primary")));
        return page;
    }

    void OpenRecordKey()
    {
        recordKeyResult.text = "";
        recordKeyResult.RemoveFromClassList("bad");
        Go(MenuPage.RecordKey);
    }

    void ApplyRecordKey()
    {
        if (!RecordKey.TryRead(recordKeyField.value, out var c, out string error))
        {
            recordKeyResult.text = error;
            recordKeyResult.AddToClassList("bad");
            return;
        }
        recordKeyResult.RemoveFromClassList("bad");
        int changed = RecordKey.Apply(c);
        bool look = recordKeyLook.value && c.look != manager.PlayerLook.Pack();
        if (look)
        {
            manager.PlayerLook = CharacterLook.Unpack(c.look);
            manager.SavePrefs();
        }
        string rec = c.Count == 0 ? "Cette clé ne contient aucun record."
            : changed == 0 ? $"Clé lue : {c.Count} record(s), mais ceux de ce PC sont déjà aussi bons."
            : $"{changed} record(s) repris sur {c.Count}. Ils seront envoyés au classement mondial.";
        recordKeyResult.text = rec + (look ? " Personnage repris." : "");
    }
}
