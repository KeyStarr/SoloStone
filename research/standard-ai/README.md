# Standard AI and replay reconstruction

We use SoloStone to train offline Standard Hearthstone agents. This snapshot lets a maintainer inspect our downstream changes and run two of our policies without a game installation.

## Try the policies

Download the two checkpoints and the optional patch from the [downstream research release](https://github.com/KeineAhnungLi/SoloStone/releases/tag/standard-ai-study-1201). Place the checkpoints beside this file. From this directory with Python and CPU PyTorch installed:

    python deck_policy.py --input example.json --checkpoint dh-ppo-b.pt
    python deck_policy.py --input example.json --checkpoint blood-dk-bc.pt

The example is a synthetic two-action choice: a ready 2-attack minion can attack a 1-health enemy hero or the player can end the turn. Both public checkpoints ranked action 0 first in our CPU smoke test. Probabilities rank supplied legal actions; the runner does not generate legal moves. Inputs contain the acting player's visible entities, resources and history, and reference those entities in each candidate. A live adapter must also supply the actual Discover offers. Do not expose hidden opponent identities, future draws or replay labels to a policy.

| Checkpoint | Training | Scope |
| --- | --- | --- |
| dh-ppo-b.pt | Demon Hunter specialist, PPO with actor-visible action consequences, 10,016 completed training games | 242 wins in 320 offline evaluation games versus our local opponent pool. Our previous specialist won 222 of 320. No ladder-strength claim. |
| blood-dk-bc.pt | Blood Death Knight specialist, behavioral cloning | Comparison checkpoint trained to imitate recorded actions. |

These inference exports contain weights, architecture, token vocabulary and deck composition. Run metadata and card display names were dropped. Attack consequences estimate the basic exchange and can miss prevention or later triggers.

## Inspect the changes

The patch is relative to upstream commit `9b69bb59c9a1e25f5afbcae04f841f633087e263`. Use a separate checkout at that revision and an absolute path to the patch:

    git apply --stat /path/to/downstream.patch
    git apply --check /path/to/downstream.patch
    git apply /path/to/downstream.patch

The snapshot spans the engine, simulation, public-hand tracking and engine proofs. It includes version-specific Standard 37.0.2 work, card logic, event choices across save/restore, analysis hooks for known random outcomes, and replay reconstruction. It is a research delta against the pinned revision. Review individual changes against current upstream before porting. The offline replay importer and live UI live in our downstream project. Applying this patch alone does not install those tools. Snapshot applicability and CPU inference were checked for this handoff; the full patched engine suite was not rerun.

## Where collaboration would help

One reproducible distinction is Eye Beam targeting a newly awakened Crow. Our fresh simulation excluded the Elusive minion as expected. Restoring a recorded position carrying modern Elusive tag 1211 = 1 alongside legacy tag 311 = 0 lost Elusive in our importer and offered an illegal target. Giving the modern tag precedence restored agreement in both affected decision windows. In another case the client enumerated placement-target pairs while the simulator represented the choices in stages. A comparison of raw option counts can falsely report a rules error.

Our importer cuts at Discover and resumes after the recorded choice. The decision itself can be scored separately when both the offers and selection are visible. Gaps in hidden state limit claims about continuation even when the public board matches.

Would you be interested in collaborating on a small replay-conformance fixture format? We could contribute anonymized synthetic positions, expected actor-visible choices, and isolated fixes against current main. Which interface would you prefer for restoring a public position and comparing legal actions, particularly staged choices? If related work already exists, we would like to use it.


## Release asset SHA-256

    c2491ae67918a2faf1a1f88b4959372ced1b27dc1cb720ad62c65d0269a83f1a  dh-ppo-b.pt
    19f524f55c14507d89e675137fa404730757a9d07677fc8c3773c89e9cd58d12  blood-dk-bc.pt
    db0ddf84c6b3458a98fc35847968885acc2702d1e29d5401b9712b12de70c1c8  downstream.patch
