using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Auras;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
	/// <summary>What a hero replacement does after the new hero and its hero power are in place. One helper for PlayCard.PlayHeroCore (a hero
	/// card played from hand) and ReplaceHeroTask (Lord Jaraxxus, Majordomo Executus), so the two paths cannot drift.</summary>
	internal static class HeroSwapRules
	{
		private static readonly Dictionary<int, Func<Game, Card>> InitialPowers = new Dictionary<int, Func<Game, Card>>();

		internal static void DeclareInitialPower(Card hero, Func<Game, Card> select) => InitialPowers.Add(hero.AssetId, select);

		internal static Card InitialPower(Hero hero) => InitialPowers.TryGetValue(hero.Card.AssetId, out var select)
			? select(hero.Game) : Cards.GetHeroPower(hero.Card[GameTag.HERO_POWER]);

		/// <summary>Moves the controller's hero-targeted auras to the new hero (AdaptiveEffect.RebindHero, HERO auras), then activates the
		/// new hero's own trigger.</summary>
		internal static void RebindAuras(Controller c, Hero oldHero, Hero hero)
		{
			BasicHeroPowerRules.EnrollPowerAuras(c, hero.HeroPower);
			void Rebind(IAura aura)
			{
				if (aura is MultiAura multiple)
					foreach (var child in multiple) Rebind(child);
				if (aura is AdaptiveEffect adaptive) adaptive.RebindHero(oldHero, hero);
				if (aura is Aura fixedAura && fixedAura.Type == AuraType.HERO && fixedAura.Owner.Controller == c)
				{
					fixedAura.DeApply(oldHero);
					fixedAura.EntityAdded(hero);
				}
			}
			foreach (var aura in c.Game.Auras.ToArray()) Rebind(aura);
			hero.Power?.Trigger?.Activate(hero);
		}
	}
}
