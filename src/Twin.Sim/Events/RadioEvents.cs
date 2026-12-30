using Twin.Sim.Radio;

namespace Twin.Sim.Events;

/// <summary>
/// A message was accepted for the radio net (backlog 0027) and waits for its turn. A replay shows who waited by the time
/// from this to <see cref="TransmissionStarted"/>.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The sender, who carries the radio.</param>
/// <param name="MessageId">The message, unique in the run.</param>
/// <param name="Net">The net it goes out on.</param>
/// <param name="Kind">The kind of message, which sets its time on the air.</param>
public sealed record TransmissionQueued(double Time, string AgentId, int MessageId, string Net, MessageKind Kind)
    : SimEvent(Time, AgentId);

/// <summary>A message went on the air (backlog 0027): the net is busy until it ends or is cut.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The sender.</param>
/// <param name="MessageId">The message.</param>
/// <param name="Net">The net it is on.</param>
/// <param name="Kind">The kind of message.</param>
public sealed record TransmissionStarted(double Time, string AgentId, int MessageId, string Net, MessageKind Kind)
    : SimEvent(Time, AgentId);

/// <summary>A message's time on the air ended and the net is free (backlog 0027); its receipts follow.</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The sender.</param>
/// <param name="MessageId">The message.</param>
public sealed record TransmissionEnded(double Time, string AgentId, int MessageId) : SimEvent(Time, AgentId);

/// <summary>A radio on the net received a message when its time on the air ended (backlog 0027).</summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The listener, who carries the receiving radio.</param>
/// <param name="MessageId">The message.</param>
/// <param name="SenderId">Who sent it.</param>
public sealed record TransmissionReceived(double Time, string AgentId, int MessageId, string SenderId) : SimEvent(Time, AgentId);

/// <summary>
/// A message was lost because its sender went out of action (backlog 0027): cut short while on the air, so the net is
/// free at once, or while still waiting for the net, with no <see cref="TransmissionStarted"/> before it. No one gets it.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The sender.</param>
/// <param name="MessageId">The message.</param>
public sealed record TransmissionCut(double Time, string AgentId, int MessageId) : SimEvent(Time, AgentId);

/// <summary>
/// The net refused a message (backlog 0027): returned by <see cref="Simulation.TryTransmit"/>, which then queues
/// nothing.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">Who tried to send it.</param>
/// <param name="Kind">The kind of message.</param>
/// <param name="Reason">Why it was refused.</param>
/// <param name="Text">The refusal as a sentence.</param>
public sealed record TransmissionRefused(double Time, string AgentId, MessageKind Kind, TransmitRefusalReason Reason, string Text)
    : SimEvent(Time, AgentId);

/// <summary>
/// A radio on the net missed a message when its time on the air ended (backlog 0027 task 2): the signal was too weak
/// where the listener was, or jammed there.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The listener, who carries the radio that missed it.</param>
/// <param name="MessageId">The message.</param>
/// <param name="SenderId">Who sent it.</param>
/// <param name="Reason">Why it was missed.</param>
public sealed record TransmissionMissed(double Time, string AgentId, int MessageId, string SenderId, MissReason Reason)
    : SimEvent(Time, AgentId);

/// <summary>
/// A radio that got a message queues it again for radios on the net that missed it (backlog 0027 task 2). A
/// <see cref="TransmissionQueued"/> for the relayed message follows.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The relay.</param>
/// <param name="MessageId">The relayed message, a new message.</param>
/// <param name="RelayOfId">The original message it passes on.</param>
public sealed record TransmissionRelayed(double Time, string AgentId, int MessageId, int RelayOfId) : SimEvent(Time, AgentId);
