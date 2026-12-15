using System;
using Qub3.Native;
int fail = 0;
void Eq(object a, object b, string n) { if (!Equals(a, b)) { Console.WriteLine("FAIL " + n + ": " + a + " != " + b); fail++; } }
Eq(WeaponHeatPresentation.Band(0.5, false), 0, "cyan");
Eq(WeaponHeatPresentation.Band(0.7, false), 1, "orange");
Eq(WeaponHeatPresentation.Band(0.9, false), 2, "red hi");
Eq(WeaponHeatPresentation.Band(0.1, true), 2, "red hot");
Eq(WeaponHeatPresentation.Alpha(false, 3), 1.0, "alpha cool");
Eq(WeaponHeatPresentation.Warning(true, true), "Weapons overheated", "warn both");
Eq(WeaponHeatPresentation.Warning(true, false), "", "warn one");
Eq(WeaponHeatPresentation.ShowLabel(false, true), true, "label");
Console.WriteLine(fail == 0 ? "Combat2Checks OK" : "Combat2Checks FAILED");
return fail;
