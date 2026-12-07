# Streamlined Logistics Features

## Gem Forge

Show Linked Gems in Gem Forge is on by default and works independently of Craft From Linked Chests. Loose gems from linked chests appear in the forge’s Gems list for insertion, upgrading, or recycling. Your backpack pays the cost and receives recycled essence.

## Skill Resets

With Craft From Linked Chests enabled, a Flame Altar skill reset or an individual skill refund can spend runes from linked chests. Kiln uses the backpack and the current base’s Magic Chests first, then takes the shortfall from linked chests. This requires Kiln 0.2.0-dev.31.18 or newer.

## Station Auto Deposit

Off by default (Settings tab, under Quick Deposit). Every Station Deposit Interval (60 s by default), production stations in a world you host put their finished items, and anything left from an earlier recipe, into your linked chests by Quick Deposit's rules: matching stacks are topped up first, then a chest named for the item's category, else a chest already holding it. Items no linked chest takes stay in the station, and queued ingredients are never moved.

## Craft From Station Outputs

Off by default (Settings tab, under Linking). Finished items still sitting in a production station count for crafting and station fills in that station's own base, after your backpack and the chests. Queued ingredients and an earlier recipe's leftovers never count.
