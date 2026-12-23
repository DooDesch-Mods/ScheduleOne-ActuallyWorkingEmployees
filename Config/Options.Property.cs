using System;
using System.Collections.Generic;

namespace ActuallyWorkingEmployees.Config
{
    public static partial class Options
    {
        public static readonly BoolOption EnableEmployeeCapacityOverride = new BoolOption("Property", "EnableEmployeeCapacityOverride",
            "Override employees per property", "Uses the employee limit below for every property. Co-op guests without this mod get errors for employees beyond the property's idle spots. Vanilla: off.",
            false, hostOnly: true, balance: true);

        public static readonly IntOption EmployeeCapacity = new IntOption("Property", "EmployeeCapacity",
            "Employees per property", "Employees a property can hold while the override is on. 0 = each property's own value.",
            0, 0, 30, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraMotel = new IntOption("Property", "ExtraMotel",
            "Extra employees: Motel Room", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraSweatshop = new IntOption("Property", "ExtraSweatshop",
            "Extra employees: Sweatshop", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraStorageUnit = new IntOption("Property", "ExtraStorageUnit",
            "Extra employees: Storage Unit", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraBungalow = new IntOption("Property", "ExtraBungalow",
            "Extra employees: Bungalow", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraBarn = new IntOption("Property", "ExtraBarn",
            "Extra employees: Barn", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraDocks = new IntOption("Property", "ExtraDocks",
            "Extra employees: Docks Warehouse", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        public static readonly IntOption ExtraManor = new IntOption("Property", "ExtraManor",
            "Extra employees: Manor", "Extra employees this property can hold on top of its own limit. 0 = no change. A property without employee spots stays at 0.",
            0, 0, 20, 1, hostOnly: true, balance: true);

        /// <summary>The extra employees of each property, by property code.</summary>
        public static IReadOnlyDictionary<string, IntOption> ExtraEmployees => _extra ??= new Dictionary<string, IntOption>(StringComparer.OrdinalIgnoreCase)
        {
            ["motelroom"] = ExtraMotel,
            ["sweatshop"] = ExtraSweatshop,
            ["storageunit"] = ExtraStorageUnit,
            ["bungalow"] = ExtraBungalow,
            ["barn"] = ExtraBarn,
            ["dockswarehouse"] = ExtraDocks,
            ["manor"] = ExtraManor,
        };
        private static Dictionary<string, IntOption> _extra;

        public static readonly BoolOption ShareIdlePoints = new BoolOption("Property", "ShareIdlePoints",
            "Share idle spots", "Extra employees share idle spots when there are fewer spots than employees.",
            true, hostOnly: true, balance: false);

        public static readonly BoolOption EmployeeCapacityLossGuard = new BoolOption("Property", "EmployeeCapacityLossGuard",
            "Protect current employees", "Refuses a lower capacity while a property has more employees than that.",
            true, hostOnly: true, balance: false);
    }
}
