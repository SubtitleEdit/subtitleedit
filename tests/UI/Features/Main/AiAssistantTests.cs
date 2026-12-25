using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Main.AiAssistant;

namespace UITests.Features.Main;

public class AiAssistantTests
{
    [AvaloniaFact]
    public void Apply_NormalizesLineBreaksAndPreservesEmptyLines()
    {
        using var settings = new FreshSettings();
        var vm = new AiAssistantViewModel(new StubWindowService())
        {
            ResultText = " One\ntwo\r\nthree\r\r\nfour\u2028five ",
        };

        vm.ApplyCommand.Execute(null);

        Assert.True(vm.ApplyPressed);
        Assert.Equal(string.Join(Environment.NewLine, "One", "two", "three", "", "four", "five"), vm.ResultToApply);
    }
}
