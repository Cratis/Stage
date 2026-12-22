// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

#if DEBUG
using Cratis.Stage.Contracts.Rendering;
using Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner.given;
using Xunit;

namespace Cratis.Stage.Rendering.Cratis.for_CratisArtifactRenderPlanner;

/// <summary>
/// Verifies that rendered update-only handlers, both model-bound and explicit, never create a row on the pinned
/// Chronicle kernel, while they do update a row that exists.
/// </summary>
public class when_verifying_update_only_projections_against_mongo : a_generated_application
{
    const string Source = """
        module Billing
          feature Invoices
            slice StateChange IssueInvoice
              command IssueInvoice
                invoiceId String identifier
                label String
                produces InvoiceIssued
                  for invoiceId
                  invoiceId = invoiceId
                  label = label
              event InvoiceIssued
                invoiceId String
                label String
            slice StateChange RenameInvoice
              command RenameInvoice
                invoiceId String identifier
                label String
                produces InvoiceRenamed
                  for invoiceId
                  invoiceId = invoiceId
                  label = label
              event InvoiceRenamed
                invoiceId String
                label String
            slice StateView BrowseInvoices
              readmodel InvoiceSummary
                invoiceId String key
                label String
              query GetInvoiceSummary => InvoiceSummary optional
                by invoiceId String
              readmodel InvoiceDetails
                invoiceId String key
                label String
              query GetInvoiceDetails => InvoiceDetails optional
                by invoiceId String
              projection InvoiceSummary => InvoiceSummary
                from InvoiceIssued key invoiceId
                  label = label
                from InvoiceRenamed key invoiceId update only
                  label = label
              projection DetailUpdates => InvoiceDetails
                from InvoiceIssued key invoiceId
                  label = label
                from InvoiceRenamed key invoiceId update only
                  label = label
        """;

    protected override ArtifactRenderPlan CreatePlan()
    {
        var plan = when_rendering_model_bound_projections.Plan(Source, true);
        var files = when_rendering_read_model_absence.Files(plan);
        Assert.Single(files, file => file.Content.Contains("updateOnly: true", StringComparison.Ordinal));
        Assert.Single(files, file => file.Content.Contains("from.UpdateOnly();", StringComparison.Ordinal));
        return plan;
    }

    [MongoFact]
    async Task should_keep_a_missing_row_missing_when_configured()
    {
        try
        {
            AddGeneratedSpecification("UpdateOnlyMongoProbe.cs", """
                using Cratis.Chronicle;
                using Cratis.Chronicle.Events;
                using Cratis.Chronicle.Registrations;
                using Cratis.Serialization;
                using Projects.Billing.Invoices.BrowseInvoices;
                using Projects.Billing.Invoices.IssueInvoice;
                using Projects.Billing.Invoices.RenameInvoice;
                using Xunit;

                namespace Projects.UpdateOnlyMongoProbe;

                public class UpdateOnlyProbe
                {
                    [Fact]
                    public async Task should_only_update_existing_rows()
                    {
                        var address = Environment.GetEnvironmentVariable("STAGE_CHRONICLE_MONGO_CONNECTION");
                        Assert.False(string.IsNullOrWhiteSpace(address));
                        using var client = new ChronicleClient(ChronicleOptions.FromConnectionString(new Cratis.Chronicle.Connections.ChronicleConnectionString(address!)),
                            namingPolicy: new CamelCaseNamingPolicy());
                        var store = await client.GetEventStore("Stage1490UpdateOnly", Guid.NewGuid().ToString("N"));
                        var registration = await store.WaitForRegistration(TimeSpan.FromSeconds(90));
                        Assert.True(registration.IsSuccess, $"Registration failed: {registration.Failure}; {string.Join("; ", registration.Failures)}");

                        await Append("transport", new InvoiceRenamed("absent", "ignored"));
                        await RowsShouldBe();

                        // The same handlers update a row that exists, so the empty result above is not a handler that never runs.
                        await Append("creation", new InvoiceIssued("existing", "original"));
                        await RowsShouldBe("existing=original");
                        await Append("transport", new InvoiceRenamed("existing", "updated"));
                        await RowsShouldBe("existing=updated");

                        await Append("transport", new InvoiceRenamed("absent", "ignored again"));
                        await RowsShouldBe("existing=updated");

                        // Creating the row later must not replay the updates that found nothing.
                        await Append("creation", new InvoiceIssued("absent", "created"));
                        await RowsShouldBe("absent=created", "existing=updated");

                        // Every handler must have passed the event before the stored rows are read; absence before that proves nothing.
                        async Task Append(EventSourceId source, object fact)
                        {
                            var appended = await store.EventLog.Append(source, fact);
                            Assert.True(appended.IsSuccess, $"Append failed: {appended}");
                            await Handled<InvoiceSummary>(appended.SequenceNumber);
                            await Handled<InvoiceDetails>(appended.SequenceNumber);
                        }

                        async Task Handled<TReadModel>(EventSequenceNumber sequenceNumber)
                        {
                            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                            while (true)
                            {
                                Assert.Empty(await store.Projections.GetFailedPartitionsForModel<TReadModel>());
                                var handled = (await store.Projections.GetStateForModel<TReadModel>()).LastHandledEventSequenceNumber;
                                if (handled.IsActualValue && handled.Value >= sequenceNumber.Value) return;
                                await Task.Delay(50, timeout.Token);
                            }
                        }

                        async Task RowsShouldBe(params string[] expected)
                        {
                            var summaries = await store.ReadModels.Materialized.GetInstances<InvoiceSummary>();
                            Assert.Equal(expected, summaries.Select(row => $"{row.InvoiceId}={row.Label}").Order(StringComparer.Ordinal));
                            var details = await store.ReadModels.Materialized.GetInstances<InvoiceDetails>();
                            Assert.Equal(expected, details.Select(row => $"{row.InvoiceId}={row.Label}").Order(StringComparer.Ordinal));
                        }
                    }
                }
                """);
            var build = await Run("update-only-build.log", "build", "Projects.csproj", "-c", "Debug", "-warnaserror", "--nologo");
            Assert.Equal(string.Empty, BuildWarnings(build));
            var test = await Run("update-only-probe.log", "test", "Projects.csproj", "-c", "Debug", "--no-build", "--no-restore", "--filter", "FullyQualifiedName~UpdateOnlyProbe.should_only_update_existing_rows", "--nologo");
            Assert.Contains("Passed!", test, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup();
        }
    }
}
#endif
