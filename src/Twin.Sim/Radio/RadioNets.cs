using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Orders;

namespace Twin.Sim.Radio;

/// <summary>
/// The radio nets of a run (backlog 0027 task 1): who carries a radio on which net, the messages waiting, the message on
/// the air on each net and what each radio has received. One speaker at a time per net; waiting messages go first
/// queued first, then by the sender's id, then by message id. The radio always works within its net (task 2 adds
/// range, terrain and jamming).
/// </summary>
internal sealed class RadioNets
{
    // Tolerance for comparing simulated times built from tick counts.
    private const double TimeEpsilon = 1e-9;

    private readonly SortedDictionary<string, string> _netOfCarrier = new(StringComparer.Ordinal);
    private readonly List<Waiting> _waiting = [];
    private readonly SortedDictionary<string, OnAir> _onAir = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<RadioMessage>> _received = new(StringComparer.Ordinal);
    private int _lastMessageId;

    /// <summary>The net of <paramref name="carrierId"/>'s radio, or null if it carries none.</summary>
    public string? NetOf(string carrierId) => _netOfCarrier.GetValueOrDefault(carrierId);

    /// <summary>Gives <paramref name="carrierId"/> a radio on <paramref name="netId"/>; the caller has checked both.</summary>
    public void Add(string carrierId, string netId) => _netOfCarrier.Add(carrierId, netId);

    /// <summary>Queues a message from a carrier whose radio works, at <paramref name="now"/>.</summary>
    public RadioMessage Queue(string senderId, MessageKind kind, object payload, double now)
    {
        var net = _netOfCarrier[senderId];
        var message = new RadioMessage(++_lastMessageId, senderId, net, kind, payload);
        // Free: nothing on the air and nothing waiting, apart from messages queued on the free net at this same moment.
        var netFree = !_onAir.ContainsKey(net)
            && _waiting.Where(w => w.Message.NetId == net).All(w => w.OnFreeNet && w.QueuedAt == now);
        _waiting.Add(new Waiting(message, now, netFree));
        return message;
    }

    /// <summary>The messages <paramref name="unitId"/>'s radio has received, oldest first.</summary>
    public IReadOnlyList<RadioMessage> ReceivedBy(string unitId) =>
        _received.TryGetValue(unitId, out var list) ? list : [];

    /// <summary>
    /// One tick of the nets: ends or cuts what is on the air, then puts the next waiting message on each free net on the
    /// air. Nets are handled in id order, listeners in id order. Returns what was received in this tick, in that order.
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
        hash.AddAll(_netOfCarrier, radio =>
        {
            hash.Add(radio.Key);
            hash.Add(radio.Value);
        });
        hash.AddAll(_waiting, waiting =>
        {
            AddMessage(hash, waiting.Message);
            hash.Add(waiting.QueuedAt);
            hash.Add(waiting.OnFreeNet);
            hash.Add(waiting.EarliestStart);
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

    private static void AddMessage(StateHasher hash, RadioMessage message)
    {
        hash.Add(message.Id);
        hash.Add(message.SenderId);
        hash.Add(message.NetId);
        hash.Add((long)message.Kind);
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
        else
        {
            hash.Add(message.Payload.ToString());
        }
    }

    private static bool OutOfAction(Simulation simulation, string unitId) =>
        simulation.GetUnit(unitId).Health == Health.OutOfAction;

    private void Deliver(
        Simulation simulation, RadioMessage message, double now, List<(string ListenerId, RadioMessage Message)> received)
    {
        foreach (var (listener, net) in _netOfCarrier)
        {
            if (net != message.NetId || listener == message.SenderId || OutOfAction(simulation, listener))
            {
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

    private sealed record OnAir(RadioMessage Message, double EndsAt);
}
