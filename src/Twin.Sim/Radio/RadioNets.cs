using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Radio;

/// <summary>
/// The radio nets of a run (backlog 0027): who carries which radio set on which net, the jammers, the messages waiting,
/// the message on the air on each net and what each radio has received. One speaker at a time per net; waiting messages
/// go first queued first, then by the sender's id, then by message id.
/// <para>
/// When a message's time on the air ends, each other working radio on the net gets it if the link budget
/// (<see cref="RadioPropagation"/>) clears its sensitivity and the jamming there (task 2); otherwise it misses it. A
/// radio that got an original message relays it, after <see cref="RadioRules.RelayDelaySeconds"/>, to those that missed
/// it and that it reaches: the strongest link relays, at equal margins the lowest id. A relayed message is not relayed
/// again.
/// </para>
/// </summary>
internal sealed class RadioNets
{
    // Tolerance for comparing simulated times built from tick counts.
    private const double TimeEpsilon = 1e-9;

    private readonly SortedDictionary<string, Radio> _radios = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, JammerOnNet> _jammers = new(StringComparer.Ordinal);
    private readonly List<Waiting> _waiting = [];
    private readonly List<PendingRelay> _pendingRelays = [];
    private readonly SortedDictionary<string, OnAir> _onAir = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<RadioMessage>> _received = new(StringComparer.Ordinal);
    private int _lastMessageId;

    /// <summary>The net of <paramref name="carrierId"/>'s radio, or null if it carries none.</summary>
    public string? NetOf(string carrierId) => _radios.GetValueOrDefault(carrierId)?.NetId;

    /// <summary>True if <paramref name="carrierId"/> carries a jammer.</summary>
    public bool HasJammer(string carrierId) => _jammers.ContainsKey(carrierId);

    /// <summary>Gives <paramref name="carrierId"/> a radio of <paramref name="set"/> on <paramref name="netId"/>; the caller has checked them.</summary>
    public void Add(string carrierId, string netId, RadioSet set) => _radios.Add(carrierId, new Radio(netId, set));

    /// <summary>Gives <paramref name="carrierId"/> a jammer on <paramref name="netId"/>; the caller has checked them.</summary>
    public void AddJammer(string carrierId, string netId, Jammer jammer) => _jammers.Add(carrierId, new JammerOnNet(netId, jammer));

    /// <summary>Queues a message from a carrier whose radio works, at <paramref name="now"/>.</summary>
    public RadioMessage Queue(string senderId, MessageKind kind, object payload, double now) =>
        Enqueue(senderId, kind, payload, null, now);

    /// <summary>The messages <paramref name="unitId"/>'s radio has received, oldest first.</summary>
    public IReadOnlyList<RadioMessage> ReceivedBy(string unitId) =>
        _received.TryGetValue(unitId, out var list) ? list : [];

    /// <summary>
    /// One tick of the nets: ends or cuts what is on the air, queues relays that are due, then puts the next waiting
    /// message on each free net on the air. Nets are handled in id order, listeners in id order. Returns what was
    /// received in this tick, relayed messages too, in that order.
    /// </summary>
    public IReadOnlyList<(string ListenerId, RadioMessage Message)> Update(Simulation simulation)
    {
        var now = simulation.TimeSeconds;
        var received = new List<(string ListenerId, RadioMessage Message)>();
        foreach (var (net, onAir) in _onAir.ToList())
        {
            var sender = onAir.Message.SenderId;
            if (OutOfAction(simulation, sender))
            {
                simulation.Log(new TransmissionCut(now, sender, onAir.Message.Id));
                _onAir.Remove(net);
            }
            else if (now >= onAir.EndsAt - TimeEpsilon)
            {
                simulation.Log(new TransmissionEnded(now, sender, onAir.Message.Id));
                Deliver(simulation, onAir.Message, now, received);
                _onAir.Remove(net);
            }
        }

        QueueDueRelays(simulation, now);
        DropWaitingFromFallenSenders(simulation, now);
        foreach (var net in _waiting.Select(w => w.Message.NetId).Distinct().Order(StringComparer.Ordinal).ToList())
        {
            if (!_onAir.ContainsKey(net))
            {
                StartNext(simulation, net, now);
            }
        }

        return received;
    }

    /// <summary>Adds the radio state to the state hash (docs/adr/0005).</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(_lastMessageId);
        hash.AddAll(_radios, radio =>
        {
            hash.Add(radio.Key);
            hash.Add(radio.Value.NetId);
            AddSet(hash, radio.Value.Set);
        });
        hash.AddAll(_jammers, jammer =>
        {
            hash.Add(jammer.Key);
            hash.Add(jammer.Value.NetId);
            hash.Add(jammer.Value.Jammer.PowerDbm);
            hash.Add(jammer.Value.Jammer.AntennaGainDbi);
            hash.Add(jammer.Value.Jammer.AntennaHeightMeters);
        });
        hash.AddAll(_waiting, waiting =>
        {
            AddMessage(hash, waiting.Message);
            hash.Add(waiting.QueuedAt);
            hash.Add(waiting.OnFreeNet);
            hash.Add(waiting.EarliestStart);
        });
        hash.AddAll(_pendingRelays, relay =>
        {
            hash.Add(relay.RelayId);
            hash.Add(relay.Original.Id);
            hash.Add(relay.DueAt);
        });
        hash.AddAll(_onAir, onAir =>
        {
            hash.Add(onAir.Key);
            AddMessage(hash, onAir.Value.Message);
            hash.Add(onAir.Value.EndsAt);
        });
        hash.AddAll(_received, received =>
        {
            hash.Add(received.Key);
            hash.AddAll(received.Value, message => AddMessage(hash, message));
        });
    }

    private static void AddSet(StateHasher hash, RadioSet set)
    {
        hash.Add(set.Name);
        hash.Add(set.FrequencyMHz);
        hash.Add(set.TransmitPowerDbm);
        hash.Add(set.AntennaGainDbi);
        hash.Add(set.AntennaHeightMeters);
        hash.Add(set.SensitivityDbm);
    }

    private static void AddMessage(StateHasher hash, RadioMessage message)
    {
        hash.Add(message.Id);
        hash.Add(message.SenderId);
        hash.Add(message.NetId);
        hash.Add((long)message.Kind);
        hash.Add(message.RelayOf?.Id);
        if (message.Payload is Order order)
        {
            hash.Add(order);
        }
        else if (message.Payload is SentOrder sent)
        {
            sent.AddTo(hash);
        }
        else if (message.Payload is OrderRefusal refusal)
        {
            refusal.AddTo(hash);
        }
        else if (message.Payload is OrderReport report)
        {
            report.AddTo(hash);
        }
        else
        {
            hash.Add(message.Payload.ToString());
        }
    }

    private static bool OutOfAction(Simulation simulation, string unitId) =>
        simulation.GetUnit(unitId).Health == Health.OutOfAction;

    private static Vec2 PositionOf(Simulation simulation, string unitId) => simulation.GetUnit(unitId).Position.Xy;

    private RadioMessage Enqueue(string senderId, MessageKind kind, object payload, RadioMessage? relayOf, double now)
    {
        var net = _radios[senderId].NetId;
        var message = new RadioMessage(++_lastMessageId, senderId, net, kind, payload, relayOf);
        // Free: nothing on the air and nothing waiting, apart from messages queued on the free net at this same moment.
        var netFree = !_onAir.ContainsKey(net)
            && _waiting.Where(w => w.Message.NetId == net).All(w => w.OnFreeNet && w.QueuedAt == now);
        _waiting.Add(new Waiting(message, now, netFree));
        return message;
    }

    // How far the link from one radio to another clears what the listener needs, in dB, and why it falls short if it
    // does: the signal must clear the listener's sensitivity and the jamming there by the margin.
    private (double Margin, MissReason Reason) Link(Simulation simulation, string fromId, string toId)
    {
        var rules = simulation.Config.Radio;
        var to = PositionOf(simulation, toId);
        var listener = _radios[toId].Set;
        var signal = RadioPropagation.ReceivedPowerDbm(
            simulation.Terrain, _radios[fromId].Set, PositionOf(simulation, fromId), listener, to, rules);
        var weak = signal - listener.SensitivityDbm;
        var jammingMilliwatts = 0.0;
        foreach (var (carrier, jammer) in _jammers)
        {
            if (jammer.NetId == _radios[toId].NetId && !OutOfAction(simulation, carrier))
            {
                var power = RadioPropagation.JammingPowerDbm(
                    simulation.Terrain, jammer.Jammer, PositionOf(simulation, carrier), listener, to, rules);
                jammingMilliwatts += Math.Pow(10, power / 10);
            }
        }

        if (jammingMilliwatts > 0)
        {
            var jammed = signal - (10 * Math.Log10(jammingMilliwatts)) - rules.JammingMarginDb;
            if (jammed < weak)
            {
                return (jammed, MissReason.Jammed);
            }
        }

        return (weak, MissReason.WeakSignal);
    }

    private bool HasGot(string listenerId, RadioMessage original) =>
        ReceivedBy(listenerId).Any(m => m.Id == original.Id || m.RelayOf?.Id == original.Id);

    private void Deliver(
        Simulation simulation, RadioMessage message, double now, List<(string ListenerId, RadioMessage Message)> received)
    {
        var original = message.RelayOf ?? message;
        var got = new SortedDictionary<string, double>(StringComparer.Ordinal); // listener -> margin of its link
        var missed = new List<string>();
        foreach (var (listener, radio) in _radios)
        {
            if (radio.NetId != message.NetId || listener == message.SenderId || OutOfAction(simulation, listener))
            {
                continue;
            }

            // A relay speaks only for those that still lack the message.
            if (message.RelayOf is not null && (listener == original.SenderId || HasGot(listener, original)))
            {
                continue;
            }

            var (margin, reason) = Link(simulation, message.SenderId, listener);
            if (margin < 0)
            {
                simulation.Log(new TransmissionMissed(now, listener, message.Id, message.SenderId, reason));
                missed.Add(listener);
                continue;
            }

            simulation.Log(new TransmissionReceived(now, listener, message.Id, message.SenderId));
            if (!_received.TryGetValue(listener, out var list))
            {
                list = [];
                _received.Add(listener, list);
            }

            list.Add(message);
            received.Add((listener, message));
            got.Add(listener, margin);
        }

        if (message.RelayOf is null)
        {
            ChooseRelays(simulation, message, got, missed, now);
        }
    }

    // For each radio that missed the message, in id order and not yet covered, the radio that got it with the strongest
    // weaker link (sender to relay, relay to listener) relays it; it covers every radio that missed it and that it
    // reaches.
    private void ChooseRelays(
        Simulation simulation, RadioMessage message, SortedDictionary<string, double> got, List<string> missed, double now)
    {
        var covered = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var listener in missed)
        {
            if (covered.Contains(listener))
            {
                continue;
            }

            string? best = null;
            var bestMargin = double.NegativeInfinity;
            foreach (var (relay, inward) in got)
            {
                var onward = Link(simulation, relay, listener).Margin;
                if (onward < 0)
                {
                    continue;
                }

                var weaker = Math.Min(inward, onward);
                if (weaker > bestMargin)
                {
                    best = relay;
                    bestMargin = weaker;
                }
            }

            if (best is null)
            {
                continue;
            }

            foreach (var other in missed.Where(m => Link(simulation, best, m).Margin >= 0))
            {
                covered.Add(other);
            }

            _pendingRelays.Add(new PendingRelay(best, message, now + simulation.Config.Radio.RelayDelaySeconds));
        }
    }

    // A relay whose carrier has fallen before its relay is due drops it; no other radio takes it over.
    private void QueueDueRelays(Simulation simulation, double now)
    {
        foreach (var relay in _pendingRelays.Where(r => now >= r.DueAt - TimeEpsilon).ToList())
        {
            _pendingRelays.Remove(relay);
            if (OutOfAction(simulation, relay.RelayId))
            {
                continue;
            }

            var original = relay.Original;
            var message = Enqueue(relay.RelayId, original.Kind, original.Payload, original, now);
            simulation.Log(new TransmissionRelayed(now, relay.RelayId, message.Id, original.Id));
            simulation.Log(new TransmissionQueued(now, relay.RelayId, message.Id, message.NetId, message.Kind));
        }
    }

    // A waiting message whose sender has gone out of action can never be said: it is lost like a cut one.
    private void DropWaitingFromFallenSenders(Simulation simulation, double now)
    {
        foreach (var waiting in _waiting.Where(w => OutOfAction(simulation, w.Message.SenderId)).ToList())
        {
            simulation.Log(new TransmissionCut(now, waiting.Message.SenderId, waiting.Message.Id));
            _waiting.Remove(waiting);
        }
    }

    private void StartNext(Simulation simulation, string net, double now)
    {
        // One already waiting out a collision stays first: a message queued right after that tick has the same time.
        var onNet = _waiting.Where(w => w.Message.NetId == net)
            .OrderBy(w => w.EarliestStart is null)
            .ThenBy(w => w.QueuedAt)
            .ThenBy(w => w.Message.SenderId, StringComparer.Ordinal)
            .ThenBy(w => w.Message.Id)
            .ToList();
        var next = onNet[0];
        if (next.EarliestStart is null)
        {
            // Two or more senders queued on a free net at the same time: they settle who speaks first.
            var collided = onNet.Where(w => w.OnFreeNet)
                .Select(w => w.Message.SenderId)
                .Distinct(StringComparer.Ordinal)
                .Count() > 1;
            next.EarliestStart = collided ? now + simulation.Config.Radio.CollisionWaitSeconds : now;
            foreach (var waiting in onNet)
            {
                waiting.OnFreeNet = false; // settled once: if the first falls during the wait, the next does not wait again
            }
        }

        if (now < next.EarliestStart - TimeEpsilon)
        {
            return;
        }

        _waiting.Remove(next);
        var message = next.Message;
        _onAir.Add(net, new OnAir(message, now + simulation.Config.Radio.AirtimeSeconds(message.Kind)));
        simulation.Log(new TransmissionStarted(now, message.SenderId, message.Id, net, message.Kind));
    }

    // A message waiting for its net. OnFreeNet: the net was free when it was queued, so it can collide with another
    // sender's queued at the same time; cleared once that is settled. EarliestStart: set when it first heads the queue.
    private sealed class Waiting(RadioMessage message, double queuedAt, bool onFreeNet)
    {
        public RadioMessage Message { get; } = message;

        public double QueuedAt { get; } = queuedAt;

        public bool OnFreeNet { get; set; } = onFreeNet;

        public double? EarliestStart { get; set; }
    }

    private sealed record Radio(string NetId, RadioSet Set);

    private sealed record JammerOnNet(string NetId, Jammer Jammer);

    private sealed record PendingRelay(string RelayId, RadioMessage Original, double DueAt);

    private sealed record OnAir(RadioMessage Message, double EndsAt);
}
