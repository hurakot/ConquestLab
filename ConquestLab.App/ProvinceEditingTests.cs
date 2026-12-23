using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ConquestLab.Core;

namespace ConquestLab.App;

static class ProvinceEditingTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("TEST FAIL: " + message);
        Console.WriteLine("OK: " + message);
    }

    public static void Run()
    {
        var doc = Cli.Demo(); doc.Phase = Phase.Map;
        var province = doc.RequireMap().Provinces[0];
        var oldOwner = doc.Factions.Single(f => f.Id == province.OwnerId);
        var newOwner = doc.Factions.Single(f => f.Relation == Relation.Enemy);
        ScenarioEditor.EditProvince(doc, province, "Восточный форт", "Первая строка\nВторая строка",
            newOwner, 2, true);
        Check(province.Name == "Восточный форт" && province.Description.Contains("Вторая строка") &&
            province.OwnerId == newOwner.Id && province.Level == 2 && province.Hp == 7 &&
            oldOwner.CapitalId == null && newOwner.CapitalId == province.Id,
            "название, описание, владелец, уровень и столица меняются на этапе карты");

        var pending = new EditorResume
        {
            SelectedProvinceId = province.Id,
            ProvinceEdit = new ProvinceEditResume { ProvinceId = province.Id, NameText = "Ещё не применено",
                DescriptionText = "Черновик описания", OwnerId = oldOwner.Id, LevelIndex = 3, Capital = false }
        };
        var entry = SaveFiles.Create(doc, pending, "Карточка", "");
        using var saved = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry)));
        var restored = SaveFiles.Read(saved);
        Check(restored.Document.RequireMap().Provinces[0].Description == province.Description &&
            restored.Editor!.ProvinceEdit!.DescriptionText == "Черновик описания" &&
            restored.Editor.ProvinceEdit.NameText == "Ещё не применено" &&
            restored.Editor.ProvinceEdit.OwnerId == oldOwner.Id && restored.Editor.ProvinceEdit.LevelIndex == 3,
            "описание и неприменённые поля карточки сохраняются раздельно");

        doc.Phase = Phase.Scenario;
        ScenarioEditor.EditProvince(doc, province, "", "", null, 3, false);
        Check(province.Name == "Провинция 1" && province.Description == "Стандартная провинция" &&
            province.OwnerId == null && province.Hp == 9 && newOwner.CapitalId == null,
            "этап сценария: значения по умолчанию, снятие владельца и столицы");

        var legacy = JsonNode.Parse(JsonSerializer.Serialize(doc))!;
        foreach (var item in legacy["Map"]!["Provinces"]!.AsArray()) item!.AsObject().Remove("Description");
        using var old = new MemoryStream(Encoding.UTF8.GetBytes(legacy.ToJsonString()));
        Check(SaveFiles.Read(old).Document.RequireMap().Provinces.All(p => p.Description == "Стандартная провинция"),
            "старые JSON получают стандартное описание провинции");

        var game = Cli.Demo(); var p = game.RequireMap().Provinces[0]; bool rejected = false;
        try { ScenarioEditor.EditProvince(game, p, "Нельзя", "Нельзя", null, 4, false); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && p.Name == "Провинция 1" && p.Level == 1, "в игре карточка не меняет свойства провинции");
    }
}
