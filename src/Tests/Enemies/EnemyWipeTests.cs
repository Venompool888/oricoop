using System;
using OriCoop.Authority;
using OriCoop.Enemies;

static class EnemyWipeTests
{
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }

    public static void Register(Action<string, Action> run)
    {
        run("T-275: single death and revive keeps killed state and rejects same-generation resurrection", delegate {
            EnemyAuthority host = new EnemyAuthority();
            EnemyAuthority guest = new EnemyAuthority();
            host.Known = guest.Known = true;
            host.OwnerSeat = guest.OwnerSeat = 2;

            // Enemy is born (Generation 1) and then killed on the guest owner.
            Check(guest.BeginEntityLife(false, 0u) && guest.Generation == 1, "initial generation");
            EnemyState dead = new EnemyState { Generation = 1, Tick = 50, Killed = true, Alive = false, Health = 0f };

            // Host mirror receives the death; a subsequent single-player revive (no checkpoint restore) does NOT reset.
            Check(EnemyOwnership.AcceptLife(0, 0, false, false, dead.Generation, dead.Tick, dead.Killed),
                "host mirror accepts initial death");
            Check(!EnemyOwnership.AcceptLife(dead.Generation, dead.Tick, true, false, 1, 55, false),
                "same-generation alive life message must not resurrect killed enemy without wipe");
            Check(!EnemyOwnership.AcceptState(dead.Generation, dead.Tick, true, 1, 60, false, false),
                "same-generation alive snapshot must not resurrect killed enemy without wipe");
            Check(!EnemyOwnership.BlankState(dead.Generation, dead.Tick, dead.Alive, dead.Killed),
                "killed state is non-blank so Resume would preserve death unless cleared on wipe");
        });

        run("T-275: team wipe reset clears killed authority so restored checkpoint spawns fresh generation", delegate {
            // Pre-wipe: guest owned enemy at Generation 2 and killed it.
            EnemyAuthority preWipe = new EnemyAuthority { Known = true, OwnerSeat = 2, Epoch = 4, Generation = 2 };
            Check(!EnemyOwnership.AcceptLife(preWipe.Generation, 100, true, false, 1, 1, false),
                "pre-wipe dead state blocks generation-1 spawn if authority is not reset");

            // Post-wipe: checkpoint restore clears tracked EnemyAuthority state on both host and guest.
            EnemyAuthority host = new EnemyAuthority { Known = true, OwnerSeat = 1 };
            EnemyAuthority guest = new EnemyAuthority();
            Check(host.BeginEntityLife(false, 0u) && host.Generation == 1, "post-wipe host spawns fresh generation 1");
            Check(EnemyOwnership.AcceptLife(guest.Generation, 0, false, false, 1, 10, false),
                "post-wipe guest mirror accepts generation-1 alive state after wipe reset");
            Check(EnemyOwnership.AcceptState(guest.Generation, 0, false, 1, 10, false, false),
                "post-wipe guest mirror accepts generation-1 alive snapshot after wipe reset");
        });

        run("T-275: C-server lease release on team wipe clears pre-wipe owner and allows clean re-seeding", delegate {
            EnemyOwnerPolicyTests.LeaseRig rig = new EnemyOwnerPolicyTests.LeaseRig();
            try
            {
                // Guest is nearer before wipe and wins lease; enemy is killed (Generation = 1).
                rig.Now = 250;
                rig.Policies[2].RequestOwnership("scene:enemy", 2f, false);
                rig.Policies[1].RequestOwnership("scene:enemy", 10f, false);
                EnemyAuthority.Policy = rig.Policies[2];
                EnemyAuthority guest = new EnemyAuthority();
                guest.RefreshPolicy("scene:enemy");
                Check(guest.Mine(2) && guest.BeginEntityLife(false, 0u) && guest.Generation == 1, "guest owns and kills enemy");

                // Single death + revive: neither side releases, guest keeps lease and Generation stays 1 (no re-seed).
                Check(!guest.NeedsInitialLeaseState(2), "no re-seed while enemy already lived in this session");

                // Team wipe: both sides release leases and drop pre-wipe actors.
                rig.Policies[1].Release("scene:enemy");
                rig.Policies[2].Release("scene:enemy");
                Check(rig.Clients[1].OwnerOf("e:scene:enemy") == 0 && rig.Clients[2].OwnerOf("e:scene:enemy") == 0,
                    "both peers releasing on wipe clears arbiter lease owner");

                // Post-wipe: host reloads first and requests lease; fresh EnemyAuthority has Generation == 0 and seeds cleanly.
                rig.Now = 500;
                rig.Policies[1].RequestOwnership("scene:enemy", 3f, false);
                EnemyAuthority.Policy = rig.Policies[1];
                EnemyAuthority hostAfterWipe = new EnemyAuthority();
                hostAfterWipe.RefreshPolicy("scene:enemy");
                Check(hostAfterWipe.Mine(1) && hostAfterWipe.NeedsInitialLeaseState(1),
                    "post-wipe host lease must require initial seed from restored placeholder");
                bool seeded = hostAfterWipe.SeedInitialLease(1, true, delegate { });
                Check(seeded && hostAfterWipe.Generation == 1, "post-wipe seed starts fresh Generation 1");
            }
            finally { EnemyAuthority.Policy = null; }
        });
    }
}
