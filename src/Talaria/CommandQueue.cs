using System;
using System.Collections.Generic;

namespace Talaria {

// The actions asked for in the window, carried out later, in the order they
// were asked for, by the controller's Update (TalariaController). An action
// must bring along what it was asked for with (the plan, the manoeuvres
// checked, ...): by the time it runs, the window may show something else.
internal sealed class CommandQueue {
  // `writes`: the command writes to Principia (see Run).
  public void Add(Action command, bool writes = false) {
    commands_.Enqueue(new Command {Execute = command, Writes = writes});
  }

  // Once per frame: carries out the commands waiting, up to the second one
  // that writes to Principia; that one and all behind it wait for the next
  // call, so that the order is kept. A command that throws is taken off the
  // queue first: the exception reaches the caller, and those behind it run at
  // the next call.
  public void Run() {
    bool written = false;
    while (commands_.Count > 0 && !(written && commands_.Peek().Writes)) {
      Command command = commands_.Dequeue();
      written |= command.Writes;
      command.Execute();
    }
  }

  private struct Command {
    public Action Execute;
    public bool Writes;
  }

  private readonly Queue<Command> commands_ = new Queue<Command>();
}

}  // namespace Talaria
