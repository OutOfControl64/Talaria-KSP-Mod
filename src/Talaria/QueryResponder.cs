using System;
using System.Collections.Generic;
using System.IO;

namespace Talaria {

// Answers Hermes' queries in the link folder ("Load from Talaria"):
// request_<id>.json with the active vessel's state, or
// reply_<id>.json with the reason it cannot. Game-independent: the controller
// supplies the state, the reason and the log. One per flight scene; Poll is
// called about once a second from the main thread.
public sealed class QueryResponder {
  public QueryResponder(string directory, string talaria_version,
                        Action<string> info, Action<string> warning,
                        Action<string> error) {
    directory_ = directory;
    talaria_version_ = talaria_version;
    info_ = info;
    warning_ = warning;
    error_ = error;
  }

  // Why queries are no longer answered with the vessel's state (an
  // unexpected exception while answering one), or null. Lasts as long as
  // this responder, i.e. until the next flight scene.
  public string StoppedBecause { get; private set; }

  // Answers the pending queries. `refusal` gives why the state may not be
  // read without a click now, or null; `read_state` reads it, or returns
  // null if Principia does not know the active vessel. An IO error is
  // retried at the next call (until the query is older than
  // HermesQuery.MaxAge); any other exception stops the answers with the
  // state. Returns a line for the window about the last state sent, or null.
  public string Poll(DateTime utc_now, Func<string> refusal,
                     Func<StateRequest> read_state) {
    List<(string id, HermesQuery query, string error)> pending;
    try {
      pending = HermesQuery.Pending(directory_, handled_, utc_now);
    } catch (Exception e) when (FileError.Is(e)) {
      warning_("Cannot look for Hermes queries: " + e.Message);
      return null;
    }
    string sent = null;
    foreach (var (id, query, error) in pending) {
      sent = Answer(id, query, error, utc_now, refusal, read_state) ?? sent;
    }
    return sent;
  }

  private string Answer(string id, HermesQuery query, string error,
                        DateTime utc_now, Func<string> refusal,
                        Func<StateRequest> read_state) {
    try {
      if (error == null && query.Kind != HermesQuery.KindState) {
        error = $"Unsupported query kind \"{query.Kind}\".";
      }
      error ??= refusal();
      if (error == null && StoppedBecause != null) {
        error = "Talaria stopped answering queries after an error " +
                $"({StoppedBecause}); use \"Send vessel state\" on the " +
                "Settings page of the Talaria window, or enter the flight " +
                "scene again.";
      }
      if (error != null) {
        WriteReply(id, error, utc_now);
        return null;
      }
      StateRequest request = read_state();
      if (request == null) {
        WriteReply(id, Messages.NoVessel, utc_now);
        return null;
      }
      request.Id = id;
      request.Write(directory_);
      info_($"Hermes query {id}: state of {request.VesselName} written");
      return $"State of {request.VesselName} sent to Hermes at " +
             $"{utc_now.ToLocalTime():HH:mm:ss} (query).";
    } catch (Exception e) when (FileError.Is(e)) {
      // Answered again at the next poll, until the query is older than
      // HermesQuery.MaxAge; otherwise Hermes would wait in vain.
      handled_.Remove(id);
      warning_($"Hermes query {id}: cannot answer, retrying: {e.Message}");
    } catch (Exception e) {
      // Not IO: something unexpected from Principia (through the bridge) or
      // KSP. Do not call them again without a click in this scene.
      StoppedBecause = e.Message;
      error_($"Hermes query {id}: failed; automatic answers are off until " +
             $"the next flight scene: {e}");
      try {
        WriteReply(id, $"Failed: {e.Message} Talaria answers no more " +
                       "queries in this flight scene.", utc_now);
      } catch (Exception f) when (FileError.Is(f)) {
        // The next poll replies with StoppedBecause.
        handled_.Remove(id);
        warning_($"Hermes query {id}: cannot reply, retrying: {f.Message}");
      }
    }
    return null;
  }

  private void WriteReply(string id, string message, DateTime utc_now) {
    new QueryReply {
        Id = id,
        Message = message,
        CreatedUtc = Format.UtcTimestamp(utc_now),
        TalariaVersion = talaria_version_,
    }.Write(directory_);
    info_($"Hermes query {id}: {message}");
  }

  private readonly string directory_;
  private readonly string talaria_version_;
  private readonly Action<string> info_, warning_, error_;
  // Queries answered or skipped, by id (the mod deletes no queries).
  private readonly HashSet<string> handled_ = new HashSet<string>();
}

}  // namespace Talaria
