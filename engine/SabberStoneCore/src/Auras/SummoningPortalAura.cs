using SabberStoneCore.Model.Entities;
using System;
using SabberStoneCore.Actions;

namespace SabberStoneCore.Auras
{
	public class SummoningPortalAura : Aura
	{
		public SummoningPortalAura() : base(AuraType.HAND) { }
		
		private SummoningPortalAura(SummoningPortalAura prototype, IPlayable owner) : base(prototype, owner)
		{
			
		}

		public override void Activate(IPlayable owner, bool cloning = false)
		{
			var instance = new SummoningPortalAura(this, owner);
			owner.OngoingEffect = instance;
			owner.Controller.HandZone.Auras.Add(instance);
			owner.Game.Auras.Add(instance);
			if (!cloning)
				instance.AuraUpdateInstructionsQueue.Enqueue(new AuraUpdateInstruction(Instruction.AddAll), 1);
		}

		public override void Update()
		{
			bool addAllProcessed = false;
			while (AuraUpdateInstructionsQueue.Count > 0)
			{
				AuraUpdateInstruction inst = AuraUpdateInstructionsQueue.Dequeue();
				switch (inst.Instruction)
				{
					case Instruction.RemoveAll:
						RemoveAll();
						return;
					case Instruction.AddAll:
						addAllProcessed = true;
						AddAll();
						break;
					case Instruction.Add:
						if (addAllProcessed) break;
						Apply(inst.Src);
						AppliedEntityIdCollection.Add(inst.Src.Id);
						break;
					case Instruction.Remove:
						if (!AppliedEntityIdCollection.Remove(inst.Src.Id))
							break;
						DeApply(inst.Src);
						break;
				}
			}
		}

		private void AddAll()
		{
			Owner.Controller.HandZone.ForEach(p =>
			{
				Apply(p);
				AppliedEntityIdCollection.Add(p.Id);
			});
		}

		private void RemoveAll()
		{
			AppliedEntityIdCollection.ForEach(Game.IdEntityDic,
				(i, dict) => DeApply(dict[i]));
			Game.Auras.Remove(this);
		}

		private static void Apply(IPlayable playable)
		{
			if (!(playable is Minion m)) return;

			// Portals stack before other discounts and share a floor. A printed zero stays zero.
			int reduction = PortalReduction(m, CostRules.ScalarAuraApplications(m) + 1) - CostRules.ScalarReduction(m);
			CostRules.BeginScalarAura(m, reduction);
			m.SetCostValue((m._modifiedCost ?? m.Card.Cost) - reduction, false);
			m._costManager?.QueueUpdate();
		}

		private new static void DeApply(IPlayable playable)
		{
			if (!(playable is Minion m) || CostRules.ScalarAuraApplications(m) == 0) return;
			int reduction = CostRules.ScalarReduction(m) - PortalReduction(m, CostRules.ScalarAuraApplications(m) - 1);
			m.SetCostValue((m._modifiedCost ?? m.Card.Cost) + reduction, false);
			CostRules.EndScalarAura(m, reduction);
			m._costManager?.QueueUpdate();
		}

		private static int PortalReduction(Minion minion, int portalCount) =>
			Math.Min(2 * portalCount, Math.Max(0, minion.Card.Cost - 1));

		public override void Clone(IPlayable clone)
		{
			Activate(clone, true);
		}
	}
}
