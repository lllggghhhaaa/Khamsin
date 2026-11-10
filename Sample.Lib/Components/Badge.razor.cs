using Khamsin;
using Microsoft.AspNetCore.Components;

namespace Sample.Lib.Components;

public partial class Badge : KhamsinComponentBase
{
    [KhamsinClasses]
    private const string Defaults = "inline-flex items-center rounded-full bg-teal-100 px-2 py-0.5 text-xs font-medium text-teal-800";
}
