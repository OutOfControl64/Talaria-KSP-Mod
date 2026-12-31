using System;
using System.Collections.Generic;
using Xunit;

namespace Talaria.Tests {

public class CommandQueueTest {
  private readonly CommandQueue queue_ = new CommandQueue();
  private readonly List<string> done_ = new List<string>();

  private void Add(string name, bool writes = false) =>
      queue_.Add(() => done_.Add(name), writes);

  [Fact]
  public void RunsNothingBeforeRunAndEachCommandOnce() {
    Add("a");
    Assert.Empty(done_);
    queue_.Run();
    queue_.Run();
    Assert.Equal(new[] {"a"}, done_);
  }

  [Fact]
  public void KeepsTheOrder() {
    Add("a");
    Add("write", writes: true);
    Add("b");
    queue_.Run();
    Assert.Equal(new[] {"a", "write", "b"}, done_);
  }

  [Fact]
  public void WritesAtMostOncePerRun() {
    Add("write 1", writes: true);
    Add("a");
    Add("write 2", writes: true);
    Add("b");
    Add("write 3", writes: true);
    queue_.Run();
    Assert.Equal(new[] {"write 1", "a"}, done_);
    queue_.Run();
    // "b" was asked for after the second write: it does not overtake it.
    Assert.Equal(new[] {"write 1", "a", "write 2", "b"}, done_);
    queue_.Run();
    Assert.Equal(new[] {"write 1", "a", "write 2", "b", "write 3"}, done_);
  }

  [Fact]
  public void AnExceptionDoesNotLoseTheCommandsBehindIt() {
    Add("a");
    queue_.Add(() => throw new InvalidOperationException("thrown"));
    Add("b");
    Assert.Throws<InvalidOperationException>(() => queue_.Run());
    Assert.Equal(new[] {"a"}, done_);
    queue_.Run();
    Assert.Equal(new[] {"a", "b"}, done_);
  }

  [Fact]
  public void AWriteThatThrowsIsNotRepeated() {
    int writes = 0;
    queue_.Add(() => {
      ++writes;
      throw new InvalidOperationException("thrown");
    }, writes: true);
    Assert.Throws<InvalidOperationException>(() => queue_.Run());
    queue_.Run();
    Assert.Equal(1, writes);
  }
}

}  // namespace Talaria.Tests
