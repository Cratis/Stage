// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Chronicle.Contracts.Sequences;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;
using Cratis.Specifications;
using Cratis.Stage.Host.for_SemanticWorldRebuilder.given;
using Xunit;

namespace Cratis.Stage.Host.for_SemanticWorldRebuilder.when_rebuilding;

public class with_empty_interval_values : a_booking_history
{
    const string FromLength = "no overlap startsAt for minutes minutes on RoomBooked per roomId";
    const string PerCustomer = "no overlap startsAt until endsAt on RoomBooked per customerId";
    const string Start = "2026-10-15T10:00:00.0000000+00:00";
    const string End = "2026-10-15T11:00:00.0000000+00:00";
    const string EmptyInstant = "0001-01-01T00:00:00.0000000+00:00";
    const string EmptyUuid = "00000000-0000-0000-0000-000000000000";
    const string WithoutOffset = "2026-10-15T11:00:00.0000000";

    [Theory]
    [InlineData("DateTime", Start, End, EmptyInstant, End)]
    [InlineData("DateTime", Start, End, Start, EmptyInstant)]
    [InlineData("DateTime", Start, End, EmptyInstant, EmptyInstant)]
    [InlineData("DateTime", Start, End, "0001-01-01T02:00:00.0000000+02:00", End)]
    [InlineData("Date", "2026-10-15", "2026-10-16", "0001-01-01", "2026-10-16")]
    [InlineData("Date", "2026-10-15", "2026-10-16", "2026-10-15", "0001-01-01")]
    void should_claim_no_period_with_an_empty_date(string type, string start, string end, string emptyStart, string emptyEnd) =>
        ShouldClaimNoPeriod(Plan(type, StartToEnd), id => Booked(id, start, end), id => Booked(id, emptyStart, emptyEnd));

    [Fact]
    void should_claim_no_period_with_an_empty_personal_length() =>
        ShouldClaimNoPeriod(Plan(new BookingTypes(Minutes: "Int pii"), FromLength), id => Booked(id, Start, End), id => Booked(id, Start, End, minutes: 0));

    [Theory]
    [InlineData("String", "anna", "")]
    [InlineData("Int", 7, 0)]
    [InlineData("Bool", true, false)]
    [InlineData("Uuid", First, EmptyUuid)]
    [InlineData("Date", "2026-10-15", "0001-01-01")]
    [InlineData("DateTime", Start, EmptyInstant)]
    void should_claim_no_period_with_an_empty_personal_scope(string type, object customerId, object empty) =>
        ShouldClaimNoPeriod(
            Plan(new BookingTypes(Customer: $"{type} pii"), PerCustomer),
            id => Booked(id, Start, End, customerId: customerId),
            id => Booked(id, Start, End, customerId: empty));

    [Fact]
    void should_rebuild_overlapping_bookings_whose_personal_scopes_are_empty() =>
        RebuildSeptember("String pii", string.Empty).Facts.Length.ShouldEqual(2);

    [Theory]
    [InlineData("String", "")]
    [InlineData("Int", 0)]
    [InlineData("Bool", false)]
    [InlineData("Uuid", EmptyUuid)]
    [InlineData("String pii", "anna")]
    void should_refuse_overlapping_bookings_with_any_other_equal_scope(string customer, object customerId) =>
        ShouldRefuse(() => RebuildSeptember(customer, customerId), "violate constraint 'NoDoubleBooking'");

    [Theory]
    [InlineData(EmptyInstant, WithoutOffset, 60, "Int", StartToEnd)]
    [InlineData(WithoutOffset, EmptyInstant, 60, "Int", StartToEnd)]
    [InlineData(EmptyInstant, End, 0, "Int", FromLength)]
    [InlineData(EmptyInstant, End, -60, "Int pii", FromLength)]
    [InlineData(WithoutOffset, End, 0, "Int pii", FromLength)]
    [InlineData(Start, WithoutOffset, 60, "Int", PerCustomer)]
    void should_refuse_an_unreadable_value_beside_an_empty_one(string start, string end, int minutes, string minutesType, string rule) =>
        ShouldRefuse(
            () => Rebuild(Plan(new BookingTypes(Minutes: minutesType, Customer: "String pii"), rule), Booked(First, start, end, minutes: minutes, customerId: string.Empty)),
            "'NoDoubleBooking' cannot read a valid interval");

    // An interval names required properties only, so stored content cannot carry a null or leave one out; the facts are changed instead.
    [Theory]
    [InlineData("startsAt", StartToEnd)]
    [InlineData("minutes", FromLength)]
    [InlineData("customerId", PerCustomer)]
    void should_claim_no_period_with_a_null_but_refuse_a_missing_value(string name, string rule)
    {
        var plan = Plan(new BookingTypes(Minutes: "Int pii", Customer: "String pii"), rule);
        var fact = Rebuild(plan, Booked(First, Start, End)).Facts.Single();
        var property = plan.Events[fact.EventContract].Properties.Single(candidate => candidate.Name == name).Id;
        var others = fact.Values.Where(value => value.TargetProperty != property).ToImmutableArray();

        SemanticRebuildConstraints.Check(plan, [fact with { Values = others.Add(new(property, SemanticValue.Null)) }]);
        ShouldRefuse(() => SemanticRebuildConstraints.Check(plan, [fact with { Values = others }]), "'NoDoubleBooking' cannot read a valid interval");
    }

    static SemanticWorld RebuildSeptember(string customer, object customerId) => Rebuild(
        Plan(new BookingTypes("Date", Customer: customer), PerCustomer),
        Booked(First, "2026-09-01", "2026-09-03", customerId: customerId),
        Booked(Second, "2026-09-02", "2026-09-04", customerId: customerId));

    // The newest event of the first booking is empty, so the second may take its period, and the third claims none beside them.
    static void ShouldClaimNoPeriod(SemanticExecutionPlan plan, Func<string, AppendedEventResponse> booked, Func<string, AppendedEventResponse> empty) =>
        Rebuild(plan, booked(First), empty(First), booked(Second), empty(Third)).Facts.Length.ShouldEqual(4);

    static void ShouldRefuse(Action rebuild, string message)
    {
        var error = Catch.Exception(rebuild);
        error.ShouldBeOfExactType<SemanticWorldRebuildRefused>();
        error.Message.ShouldContain(message);
    }
}
