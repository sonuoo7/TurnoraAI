namespace Turnora.Queue.Domain;

public enum FlowAction { CheckIn, Dispatch, Complete, Cancel, NoShow }

public sealed class InvalidTransition(string code) : Exception(code);

public static class VisitFlow
{
    public static string Next(string state, FlowAction action, DateTimeOffset now, DateTimeOffset? start, DateTimeOffset? end) =>
        (state, action) switch
        {
            ("Booked", FlowAction.CheckIn) when now >= start && now < end => "Waiting",
            ("Booked", FlowAction.NoShow) when now >= end => "NoShow",
            ("Booked", FlowAction.CheckIn or FlowAction.NoShow) => throw new InvalidTransition("outside_window"),
            ("Waiting", FlowAction.Dispatch) => "InService",
            ("InService", FlowAction.Complete) => "Completed",
            ("Booked" or "Waiting", FlowAction.Cancel) => "Cancelled",
            _ => throw new InvalidTransition("illegal_transition")
        };

    public static double RemainingMinutes(int duration, DateTimeOffset started, DateTimeOffset now) =>
        Math.Max(0, duration - Math.Max(0, (now - started).TotalMinutes));
}
