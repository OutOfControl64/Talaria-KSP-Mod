using System;
using Xunit;

namespace Talaria.Tests {

public class FlightPlanStartTest {
  private static readonly Guid a_ = Guid.NewGuid();
  private static readonly Guid b_ = Guid.NewGuid();
  private static readonly DateTime t_ = new DateTime(2026, 10, 9, 12, 0, 0);

  [Fact]
  public void ReadsAtOnceThenOnceAPeriod() {
    var start = new FlightPlanStart();
    int reads = 0;
    Func<double?> read = () => {
      ++reads;
      return 100;
    };
    Assert.False(start.IsCurrent(a_));
    Assert.Null(start.ReadIfDue(10, a_, t_, read));
    Assert.Equal(1, reads);
    Assert.True(start.IsCurrent(a_));
    Assert.Equal(100, start.Value);
    start.ReadIfDue(10.5f, a_, t_, read);
    Assert.Equal(1, reads);
    start.ReadIfDue(11, a_, t_, read);
    Assert.Equal(2, reads);
  }

  [Fact]
  public void ReadsAtOnceForAnotherVesselOrWhenStale() {
    var start = new FlightPlanStart();
    int reads = 0;
    Func<double?> read = () => {
      ++reads;
      return null;
    };
    start.ReadIfDue(10, a_, t_, read);
    Assert.False(start.IsCurrent(b_));
    start.ReadIfDue(10.1f, b_, t_, read);
    Assert.Equal(2, reads);
    Assert.True(start.IsCurrent(b_));
    Assert.Null(start.Value);
    start.MarkStale();
    start.ReadIfDue(10.2f, b_, t_, read);
    Assert.Equal(3, reads);
  }

  [Fact]
  public void AFailureStopsTheAutomaticReadsUntilARead() {
    var start = new FlightPlanStart();
    Exception e = start.ReadIfDue(10, a_, t_,
                                  () => throw new InvalidOperationException(
                                      "bad"));
    Assert.IsType<InvalidOperationException>(e);
    Assert.Equal("bad", start.Error);
    Assert.False(start.IsCurrent(a_));
    Assert.False(start.Due(20, a_));
    start.Read(20, a_, t_, () => 5);
    Assert.Null(start.Error);
    Assert.Equal(5, start.Value);
    Assert.Equal(t_, start.ReadAt);
  }
}

}  // namespace Talaria.Tests
