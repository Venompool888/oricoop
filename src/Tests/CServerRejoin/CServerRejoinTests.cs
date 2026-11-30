using System;
using System.Collections.Generic;
using System.Net;
using OriCoop;
using OriCoop.Authority;
using OriCoop.Ui;

// T-265 regression tests: old C-server host leaves room, remaining member becomes arbiter,
// then old host (or any joiner) rejoins the same room as Joiner (host=0) and gets assigned seat P1.
static class CServerRejoinTests
{
    static int failures;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(what + ": expected '" + expected + "', got '" + actual + "'");
    }

    sealed class TestRoom
    {
        public readonly Arbiter Server = new Arbiter("833377", new ArbiterOptions(), 1000);
        public readonly Dictionary<int, CServerClient> Clients = new Dictionary<int, CServerClient>();
        public readonly Dictionary<int, bool> InGame = new Dictionary<int, bool>();
        public double NowMs = 1000;

        public CServerClient Connect(byte mode, byte[] token, ulong steam, string nick, bool localInGame)
        {
            CServerClient c = new CServerClient(new IPEndPoint(IPAddress.Loopback, 9), mode, "833377", token, 1,
                new CsIdentity[] { new CsIdentity { Steam = steam, Nick = nick } });
            c.ProtectInGameArbiter = true;
            c.ObserveLocalStatus(localInGame);
            CsMessage req = new CsMessage { Type = CsWire.CsJoin, Mode = mode, Code = "833377",
                Token = token ?? new byte[16], Count = 1 };
            req.Identities.Add(new CsIdentity { Steam = steam, Nick = nick });
            int seat; byte[] welcome;
            List<Outgoing> outMsgs = Server.Join(req, NowMs, out seat, out welcome);
            if (seat > 0)
            {
                Clients[seat] = c;
                InGame[seat] = localInGame;
            }
            c.Receive(welcome);
            Deliver(outMsgs);
            return c;
        }

        public void ExchangeStatuses()
        {
            foreach (KeyValuePair<int, CServerClient> sender in new List<KeyValuePair<int, CServerClient>>(Clients))
            {
                bool g = InGame.ContainsKey(sender.Key) && InGame[sender.Key];
                foreach (KeyValuePair<int, CServerClient> receiver in new List<KeyValuePair<int, CServerClient>>(Clients))
                    if (receiver.Key != sender.Key) receiver.Value.ObserveRemoteStatus(sender.Key, g);
            }
        }

        public void SetInGame(int seat, bool inGame)
        {
            InGame[seat] = inGame;
            Clients[seat].ObserveLocalStatus(inGame);
            foreach (KeyValuePair<int, CServerClient> receiver in new List<KeyValuePair<int, CServerClient>>(Clients))
                if (receiver.Key != seat) receiver.Value.ObserveRemoteStatus(seat, inGame);
        }

        public void ReleaseLeave(int seat)
        {
            List<Outgoing> outMsgs = Server.Handle(seat, new CsMessage { Type = CsWire.CsSeatRelease, Target = 0 }, NowMs);
            Clients.Remove(seat);
            InGame.Remove(seat);
            Deliver(outMsgs);
        }

        public void Disconnect(int seat)
        {
            List<Outgoing> outMsgs = Server.Offline(seat, NowMs);
            Clients.Remove(seat);
            InGame.Remove(seat);
            Deliver(outMsgs);
        }

        void Deliver(List<Outgoing> msgs)
        {
            foreach (Outgoing o in msgs)
            {
                if (o.To == 0)
                {
                    foreach (CServerClient c in new List<CServerClient>(Clients.Values)) c.Receive(o.Message);
                }
                else if (o.To > 0)
                {
                    CServerClient c;
                    if (Clients.TryGetValue(o.To, out c)) c.Receive(o.Message);
                }
                else
                {
                    int skip = -o.To;
                    foreach (KeyValuePair<int, CServerClient> kv in new List<KeyValuePair<int, CServerClient>>(Clients))
                        if (kv.Key != skip) kv.Value.Receive(o.Message);
                }
            }
        }
    }

    static CsRoomModel BuildModel(CServerClient client, bool canHost, params int[] playingSeats)
    {
        CsRoomModel m = new CsRoomModel(delegate(string key) { return L10n.T(key, true); });
        m.OwnerSeat = client.ArbiterSeat;
        m.CanHost = canHost;
        HashSet<int> playing = new HashSet<int>(playingSeats);
        for (int s = 1; s <= CsRoomModel.SeatCount; s++)
        {
            bool local = client.Seats.Contains(s);
            m.Seats[s].Taken = client.SeatTaken(s) || local;
            m.Seats[s].Online = client.SeatOnlineNow(s) || local;
            m.Seats[s].Local = local;
            m.Seats[s].Nick = client.SeatNick(s);
            if (m.Seats[s].Nick.Length == 0) m.Seats[s].Nick = "P" + s;
            m.Seats[s].Playing = !local && playing.Contains(s);
        }
        return m;
    }

    static string Bar(CsRoomModel m)
    {
        List<string> items = new List<string>();
        foreach (CsRoomBarItem item in m.Bar()) items.Add(item.Action + (item.Enabled ? "" : "(off)"));
        return string.Join(",", items.ToArray());
    }

    static void Run(string name, Action test)
    {
        try { test(); Console.WriteLine("ok " + name); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + ": " + e.GetType().Name + ": " + e.Message); }
    }

    static int Main()
    {
        Run("T-265: joiner assigned P1 while P2 is in-game keeps P2 arbiter and guest UI", delegate
        {
            TestRoom room = new TestRoom();
            CServerClient host = room.Connect(0, null, 1001, "Host", false);
            Equal(1, host.ArbiterSeat, "creator immediately arbiter");
            Equal(true, host.IsArbiter, "creator IsArbiter");

            CServerClient p2 = room.Connect(1, null, 1002, "Member", false);
            room.ExchangeStatuses();
            Equal(1, p2.ArbiterSeat, "p2 sees host P1");
            Equal(false, p2.IsArbiter, "p2 is guest");

            room.SetInGame(1, true);
            room.SetInGame(2, true);
            room.ReleaseLeave(1);
            Equal(2, p2.ArbiterSeat, "p2 promoted arbiter after P1 left");
            Equal(true, p2.IsArbiter, "p2 IsArbiter after P1 left");

            // Old host rejoins same room as Joiner (host=0 / mode=1); v0.2.4 Arbiter assigns seat P1.
            CServerClient rejoiner = room.Connect(1, null, 1001, "Host", false);
            try
            {
                Equal(1, rejoiner.PrimarySeat, "rejoiner assigned seat P1 by v0.2.4 server");
                // Before MsgStatus arrives: P2 keeps arbiter (2) and rejoiner does not claim arbiter (0, IsArbiter=false).
                Equal(2, p2.ArbiterSeat, "P2 keeps arbiter on CsRoster before MsgStatus");
                Equal(true, p2.IsArbiter, "P2 remains IsArbiter on CsRoster");
                Equal(false, rejoiner.IsArbiter, "rejoiner must NOT claim arbiter while remote status is pending");

                room.ExchangeStatuses();
                Equal(2, p2.ArbiterSeat, "P2 keeps arbiter after P1 reports menu status");
                Equal(true, p2.IsArbiter, "P2 remains IsArbiter after P1 reports menu status");
                Equal(2, rejoiner.ArbiterSeat, "rejoiner follows in-game arbiter P2");
                Equal(false, rejoiner.IsArbiter, "rejoiner is guest");

                CsRoomModel ui = BuildModel(rejoiner, false, 2);
                Equal("成员", ui.Row(1).Role, "rejoiner P1 row role");
                Equal("房主", ui.Row(2).Role, "in-game P2 row role");
                Equal(false, ui.IsManager, "rejoiner must not manage room");
                Equal("Start,Ready,Leave", Bar(ui), "rejoiner bar");
                Equal("加入游戏", ui.Bar()[0].Label, "rejoiner primary button");

                // Once rejoiner finishes loading P2's save and enters gameplay, P2 STILL stays arbiter.
                room.SetInGame(1, true);
                Equal(2, p2.ArbiterSeat, "P2 stays arbiter after P1 loads into gameplay");
                Equal(true, p2.IsArbiter, "P2 stays IsArbiter after P1 loads into gameplay");
                Equal(2, rejoiner.ArbiterSeat, "rejoiner keeps P2 as arbiter in gameplay");
                Equal(false, rejoiner.IsArbiter, "rejoiner stays guest in gameplay");
            }
            finally { rejoiner.Leave(); host.Leave(); p2.Leave(); }
        });

        Run("T-265: 3P in-game room keeps P2 arbiter on P1 join and hands over cleanly if P2 later leaves", delegate
        {
            TestRoom room = new TestRoom();
            CServerClient host = room.Connect(0, null, 1001, "Host", false);
            CServerClient p2 = room.Connect(1, null, 1002, "P2", false);
            CServerClient p3 = room.Connect(1, null, 1003, "P3", false);
            room.ExchangeStatuses();
            room.SetInGame(1, true);
            room.SetInGame(2, true);
            room.SetInGame(3, true);
            room.ReleaseLeave(1);
            Equal(2, p2.ArbiterSeat, "P2 promoted");
            Equal(2, p3.ArbiterSeat, "P3 follows P2");

            CServerClient joiner = room.Connect(1, null, 1004, "Joiner", false);
            try
            {
                room.ExchangeStatuses();
                Equal(2, joiner.ArbiterSeat, "joiner P1 follows P2");
                Equal(2, p2.ArbiterSeat, "P2 stays arbiter");
                Equal(2, p3.ArbiterSeat, "P3 stays following P2");

                // If P2 leaves while P1 is still on the title/loading, in-game P3 becomes arbiter, NOT title P1.
                room.ReleaseLeave(2);
                Equal(3, joiner.ArbiterSeat, "title joiner follows in-game P3 after P2 leaves");
                Equal(3, p3.ArbiterSeat, "in-game P3 promoted over title joiner P1");
                Equal(true, p3.IsArbiter, "P3 is new arbiter");
            }
            finally { joiner.Leave(); host.Leave(); p3.Leave(); }
        });

        Run("T-265: 3P handover promotes P1 once P1 has entered gameplay before P2 leaves", delegate
        {
            TestRoom room = new TestRoom();
            CServerClient host = room.Connect(0, null, 1001, "Host", false);
            CServerClient p2 = room.Connect(1, null, 1002, "P2", false);
            CServerClient p3 = room.Connect(1, null, 1003, "P3", false);
            room.ExchangeStatuses();
            room.SetInGame(1, true);
            room.SetInGame(2, true);
            room.SetInGame(3, true);
            room.ReleaseLeave(1);

            CServerClient joiner = room.Connect(1, null, 1004, "Joiner", false);
            try
            {
                room.ExchangeStatuses();
                room.SetInGame(1, true);
                Equal(2, p2.ArbiterSeat, "P2 still arbiter while online");
                room.ReleaseLeave(2);
                Equal(1, joiner.ArbiterSeat, "loaded P1 promoted when P2 leaves");
                Equal(true, joiner.IsArbiter, "loaded P1 becomes IsArbiter");
                Equal(1, p3.ArbiterSeat, "P3 follows promoted P1");
            }
            finally { joiner.Leave(); host.Leave(); p3.Leave(); }
        });

        Run("T-158: brief in-game disconnect + token rejoin restores seat 1 arbiter", delegate
        {
            TestRoom room = new TestRoom();
            CServerClient host = room.Connect(0, null, 1001, "Host", false);
            CServerClient p2 = room.Connect(1, null, 1002, "P2", false);
            room.ExchangeStatuses();
            room.SetInGame(1, true);
            room.SetInGame(2, true);
            byte[] token = host.Token;
            room.Disconnect(1);
            Equal(2, p2.ArbiterSeat, "P2 takes over while P1 is offline");

            CServerClient reconnected = room.Connect(2, token, 1001, "Host", true);
            try
            {
                room.ExchangeStatuses();
                Equal(1, reconnected.PrimarySeat, "token rejoin recovers seat 1");
                Equal(1, reconnected.ArbiterSeat, "reconnected in-game P1 resumes arbiter");
                Equal(true, reconnected.IsArbiter, "reconnected P1 IsArbiter");
                Equal(1, p2.ArbiterSeat, "P2 yields back to reconnected in-game P1");
                Equal(false, p2.IsArbiter, "P2 is guest again");
            }
            finally { reconnected.Leave(); host.Leave(); p2.Leave(); }
        });

        Run("joiner alone in lobby without save cannot start as host", delegate
        {
            TestRoom room = new TestRoom();
            CServerClient host = room.Connect(0, null, 1001, "Host", false);
            CServerClient joiner = room.Connect(1, null, 1002, "Joiner", false);
            room.ExchangeStatuses();
            room.ReleaseLeave(1);
            Equal(2, joiner.ArbiterSeat, "sole remaining joiner is seat 2");
            CsRoomModel ui = BuildModel(joiner, false);
            ui.Seats[2].Ready = true;
            Equal(false, ui.CanStart, "joiner without local save must not be allowed to start as host");
            Equal("Start(off),Ready,Kick(off),Leave", Bar(ui), "start disabled and switch save omitted");
            host.Leave(); joiner.Leave();
        });

        Run("T-265: JoinProceedGate fires once after 0.6s and never loops per frame", delegate
        {
            JoinProceedGate gate = new JoinProceedGate();
            // Before 0.6s: sets connected timestamp on first partner frame, waits.
            Equal(false, gate.ShouldProceed(true, true, false, false, 10.0f), "first partner frame");
            Equal(true, gate.ConnectedShown, "connected timestamp recorded");
            Equal(false, gate.ShouldProceed(true, true, false, false, 10.59f), "before 0.6s");
            // At 0.6s: fires exactly once.
            Equal(true, gate.ShouldProceed(true, true, false, false, 10.60f), "at 0.6s");
            // Subsequent frames MUST NOT fire again, whether room screen is visible, confirmed, or closed!
            for (int f = 1; f <= 500; f++)
            {
                float t = 10.60f + f * 0.011f;
                Equal(false, gate.ShouldProceed(true, true, false, true, t), "after confirmed frame " + f);
                Equal(false, gate.ShouldProceed(true, true, false, false, t), "even if not confirmed frame " + f);
            }
            // Reset allows a fresh join attempt.
            gate.Reset();
            Equal(false, gate.ConnectedShown, "reset clears timestamp");
            Equal(false, gate.ShouldProceed(true, true, false, false, 20.0f), "first frame after reset");
            Equal(true, gate.ShouldProceed(true, true, false, false, 20.6f), "fires once after reset");
        });

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
