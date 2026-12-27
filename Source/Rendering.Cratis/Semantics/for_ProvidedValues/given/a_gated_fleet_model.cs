// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Screenplay;
using Cratis.Screenplay.Semantics;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.Semantics.for_ProvidedValues.given;

/// <summary>
/// The <see cref="an_available_fleet_model"/> with every kind of gate: audience, reusable availability, condition and negation on a module,
/// feature, slice, command, query, screen and rehearsal.
/// </summary>
internal static class a_gated_fleet_model
{
    internal const string Source = """
        audience Customer
          description "Customers of the product"

        audience Plus
          description "Customers on the Plus package"

        audience Beta
          description "Tenants in the beta"

        audience Preview
          description "Tenants trying what comes next"

        availability DataQuality
          description "Sold with Plus once the region is known"
          for Plus
          when $context.region == "Nordics"

        module Fleet
          available for Customer
          provide region String from "Nordics"
          provide limit Int from 5

          feature Vessels
            available with DataQuality

            slice StateChange RegisterVessel
              available for Beta
              command RegisterVessel
                available for Plus or Beta and not Preview
                vesselId Uuid identifier
                name String
                produces VesselRegistered
                  for vesselId
                  name = name
              event VesselRegistered
                name String

            slice StateView Vessels
              query VesselByKey => Vessel optional
                available when $context.region == "Nordics" and $context.limit >= 3
                by vesselId Uuid

              readmodel Vessel
                vesselId Uuid key
                name String

              projection Vessels => Vessel
                from VesselRegistered
                  vesselId = $eventSourceId
                  name = name

              screen VesselList
                available for Plus
                title "Vessels"

        rehearsal Staging
          available for Beta or Preview
          overrides narrow for Beta and not Preview
        """;

    /// <summary>
    /// Compiles the model and admits its screens, which a compilation on its own leaves out.
    /// </summary>
    /// <returns>The compilation with its screens.</returns>
    internal static SemanticCompilation Compile()
    {
        var syntax = new ScreenplayCompiler().Parse(Source);
        Assert.True(syntax.Success, string.Join("; ", syntax.Diagnostics));
        var admitted = global::Cratis.Screenplay.Ui.ExecutableScreens.Admit(syntax.Value!, a_fleet_model.Compile(Source));
        Assert.True(admitted.Success, string.Join("; ", admitted.Refusals));
        return admitted.Compilation!;
    }
}
#endif
