using Khamsin;
using Microsoft.AspNetCore.Components;

namespace Sample.Lib.Components;

public partial class Card : KhamsinComponentBase
{
    [KhamsinClasses]
    private const string Defaults = "rounded-lg border border-ink-200 bg-white p-4 shadow-sm";
}
