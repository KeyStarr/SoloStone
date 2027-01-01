#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License.
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	public class CopyCthun : SimpleTask
	{
        // A nested trigger here splits Frozen Clone's two hand additions into separate client task lists.
        internal override bool InlineHistory => true;

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target,
			in TaskStack stack = null)
		{
			if (!(source is IPlayable playableSource))
				return TaskState.STOP;

			if (controller.ProxyCthun == 0)
				return TaskState.STOP;

			var proxyCthun = (Minion) game.IdEntityDic[controller.ProxyCthun];
			var minionTarget = (Minion) target;
			(proxyCthun.OngoingEffect as OngoingEnchant)?.Update();

			int targetAtkGain = proxyCthun.AttackDamage - proxyCthun.Card.ATK;
			int targetHpGain = proxyCthun.BaseHealth - proxyCthun.Card.Health;
			int alreadyAtk = minionTarget[CthunRules.EyestalkSyncedAtk];
			int alreadyHp = minionTarget[CthunRules.EyestalkSyncedHp];
			int atkDelta = targetAtkGain - alreadyAtk;
			int hpDelta = targetHpGain - alreadyHp;
			bool grantTaunt = proxyCthun.HasTaunt && !minionTarget.HasTaunt;

			if (atkDelta == 0 && hpDelta == 0 && !grantTaunt)
				return TaskState.COMPLETE;

			if (game.History && alreadyAtk == 0 && alreadyHp == 0)
			{
				if (playableSource.AppliedEnchantments == null)
					playableSource.AppliedEnchantments = new List<Enchantment>();

				if (proxyCthun.AppliedEnchantments != null)
					foreach (Enchantment e in proxyCthun.AppliedEnchantments)
					{
						Enchantment instance =
							Enchantment.CopyAttachment(in controller, minionTarget, minionTarget, e);
						if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] > 0)
						{
							instance[GameTag.TAG_SCRIPT_DATA_NUM_1] = e[GameTag.TAG_SCRIPT_DATA_NUM_1];
							if (e[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0)
								instance[GameTag.TAG_SCRIPT_DATA_NUM_2] = e[GameTag.TAG_SCRIPT_DATA_NUM_2];
						}
					}
			}

			if (playableSource.OngoingEffect == null)
				proxyCthun.OngoingEffect?.Clone(playableSource);

			if (atkDelta != 0) minionTarget.AttackDamage += atkDelta;
			if (hpDelta != 0) minionTarget.BaseHealth += hpDelta;
			if (grantTaunt) minionTarget.HasTaunt = true;
			minionTarget[CthunRules.EyestalkSyncedAtk] = targetAtkGain;
			minionTarget[CthunRules.EyestalkSyncedHp] = targetHpGain;

			return TaskState.COMPLETE;
		}
	}
}
