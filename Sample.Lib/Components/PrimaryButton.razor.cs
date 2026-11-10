using Khamsin;
using Microsoft.AspNetCore.Components;

namespace Sample.Lib.Components;

public partial class PrimaryButton : KhamsinComponentBase
{
    [KhamsinClasses]
    private const string Defaults = "inline-flex items-center justify-center rounded-md bg-ocean-600 px-4 py-2 text-sm font-semibold text-white shadow-sm transition hover:bg-ocean-700 focus-visible:outline-2 focus-visible:outline-offset-2 active:bg-ocean-800 disabled:cursor-not-allowed disabled:opacity-50";
}
