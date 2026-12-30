# When an attack hits

*Speed* was called *Rage* in the editor before version 0.85.0.
It also decides who goes first, see `battle-data.md`.

Found in the routine at `05:B5E3` (SNES address) and checked against the running game with all 256 random values for 37 combinations.

An attack hits when at least **two** of these three are true:

1. **Battle power:** the attacker has at least as much as the target. A fighter whose card has his own symbol, or the wild one, counts
   with a quarter more. The game leaves some battlers out of this; which ones was not looked into.
2. **Card:** the attack value of the attacker's card is at least as high as the one of the target. Z counts as 10. When the same target is
   attacked several times in a row, its value counts one less for every further attack.
3. **Accuracy roll:** a random number from 0 to 15 is not higher than *accuracy - Speed of the target*.

| Battle power and card | Chance |
| --- | --- |
| Both are true | Always hits |
| One is true | (accuracy - Speed + 1) out of 16, at most 100 % |
| None is true | Never hits |

* Accuracy 255 always hits, whatever the rest is.
* The subtraction only has one byte. When the Speed is higher than the accuracy, the result becomes a very large number, and the roll always
  succeeds. The original values rarely get there: accuracies are mostly 14 to 16, and the Speed of most battlers is 0 to 7.
* A counterattack uses the accuracy of the first slot of the battler.
* A target with bit 7 set in its state (`+19`) is always hit. What sets it was not looked into.

Example: accuracy 16 against Speed 4 is 13 out of 16, or 81 %, when one of the first two is true.
