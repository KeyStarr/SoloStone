#region copyright
// SabberStone, Hearthstone Simulator in C# .NET Core
// Copyright (C) 2017-2019 SabberStone Team, darkfriend77 & rnilva
//
// SabberStone is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as
// published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version.
//
// SabberStone is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
#endregion
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Tasks.SimpleTasks
{
	/// <summary>
	/// Generates several copies of one card directly into the controller's deck and shuffles them as a single batch.
	/// The fixed count is a card-editor slot ("add:&lt;cardId&gt;:&lt;count&gt;"), so a "Shuffle 4 ..." card can use the
	/// same count convention as AddCardTo while keeping the generated cards hidden.
	/// </summary>
	public class AddGeneratedToDeckTask : SimpleTask
	{
		private readonly Card _card;
		private readonly int _count;

		public AddGeneratedToDeckTask(string cardId, int count)
		{
			_card = Cards.FromId(cardId);
			_count = count;
		}

		public AddGeneratedToDeckTask(Card card, int count)
		{
			_card = card;
			_count = count;
		}

		/// <summary>The generated card definition and its fixed count before a player's slot edit.</summary>
		public Card AddedCard => _card;
		public int Amount => _count;

		public override TaskState Process(in Game game, in Controller controller, in IEntity source,
			in IPlayable target, in TaskStack stack = null)
		{
			if (!(source is IPlayable sourceCard)) return TaskState.STOP;
			int count = sourceCard.Card.EffectValue("add:" + _card.Id + ":" + _count, _count);
			if (count < 1) return TaskState.COMPLETE;

			using var shuffle = game.Facts.Shuffle(controller.Id);
			for (int i = 0; i < count && !controller.DeckZone.IsFull; i++)
				controller.DeckZone.AddGenerated(_card, source, shuffle: true);

			return TaskState.COMPLETE;
		}
	}
}
