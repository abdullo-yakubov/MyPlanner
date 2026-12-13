using MyPlanner.Domain.Fitness;
using Xunit;

namespace MyPlanner.DomainTests;

public sealed class FitnessTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly Guid _bench = Exercise.BuiltIn.First(e => e.Kind == ExerciseKind.Strength).Id;
    private readonly Guid _run = Exercise.BuiltIn.First(e => e.Kind == ExerciseKind.Cardio).Id;

    [Fact]
    public void Adding_the_same_set_twice_does_not_duplicate_it()
    {
        var set = Set(_bench, reps: 10, weight: 50m);
        var workout = Workout.Create(Today, "Грудь").Value.AddSet(set).Value.AddSet(set).Value;

        Assert.Single(workout.Sets);
        Assert.Empty(workout.RemoveSet(set.Id).Sets);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(0, null, null)]
    [InlineData(null, 1441, null)]
    [InlineData(null, null, 0)]
    public void Empty_or_out_of_range_sets_are_rejected(int? reps, int? minutes, int? distance)
    {
        var set = new WorkoutSet(Guid.NewGuid(), _bench, reps, null, minutes, distance);

        Assert.True(Workout.Create(Today, "Тест").Value.AddSet(set).IsFailure);
    }

    [Fact]
    public void Records_and_period_totals_are_computed_from_history()
    {
        var workout = Workout.Create(Today, "Смешанная").Value
            .AddSet(Set(_bench, reps: 10, weight: 50m)).Value
            .AddSet(Set(_bench, reps: 5, weight: 60m)).Value
            .AddSet(Set(_run, minutes: 30, distance: 5.2m)).Value;
        var old = Workout.Create(Today.AddDays(-30), "Старая").Value.AddSet(Set(_bench, reps: 20, weight: 40m)).Value;

        var records = FitnessStats.Records([workout, old]).Single(r => r.ExerciseId == _bench);
        var period = FitnessStats.Period([workout, old], Exercise.BuiltIn, Today, Today);

        Assert.Equal((60m, 20), (records.MaxWeightKg, records.MaxReps));
        Assert.Equal(new FitnessPeriod(1, 3, 30, 5.2m, 800m), period);
    }

    [Fact]
    public void Weight_and_wellness_have_one_record_per_day()
    {
        Assert.Equal(BodyWeight.Create(Today, 70m).Value.Id, BodyWeight.Create(Today, 71m).Value.Id);
        Assert.Equal(WellnessEntry.For(Today).Id, WellnessEntry.For(Today).Id);
        Assert.NotEqual(WellnessEntry.For(Today).Id, WellnessEntry.For(Today.AddDays(1)).Id);
        Assert.True(BodyWeight.Create(Today, 19m).IsFailure);
    }

    [Fact]
    public void Water_is_clamped_and_ratings_are_limited()
    {
        var entry = WellnessEntry.For(Today);

        Assert.Equal(0, entry.AddWater(-250).WaterMl);
        Assert.Equal(WellnessEntry.MaxWaterMl, entry.AddWater(20_000).WaterMl);
        Assert.True(entry.Rate(6, null).IsFailure);
        Assert.Null(entry.Rate(5, null).Value.Energy);
    }

    private static WorkoutSet Set(Guid exercise, int? reps = null, decimal? weight = null, int? minutes = null, decimal? distance = null) =>
        new(Guid.NewGuid(), exercise, reps, weight, minutes, distance);
}
