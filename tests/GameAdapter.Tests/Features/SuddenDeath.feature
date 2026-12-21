Feature: Sudden death in the in-game duel
  From turn 15 card damage is doubled. Every third turn from turn 15 both players
  lose HP that block cannot stop: 5 on turn 15, 10 on turn 18, 15 on turn 21.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario Outline: Damage and HP loss by turn
    Given the duel is on turn <turn>
    When the turn is played out: Alice plays Strike and Bob plays nothing
    Then Bob has <bob> HP
    And Alice has <alice> HP

    Examples:
      | turn | bob | alice |
      | 14   | 74  | 80    |
      | 15   | 63  | 75    |
      | 16   | 68  | 80    |
      | 18   | 58  | 70    |
      | 21   | 53  | 65    |

  Scenario: HP loss ignores block
    Given the duel is on turn 15
    When the turn is played out: Alice plays Defend, Defend and Bob plays nothing
    Then Alice has 75 HP

  Scenario: Poison is not doubled
    Given the duel is on turn 14
    When the turn is played out: Alice plays Deadly Poison and Bob plays nothing
    Then Bob has 75 HP
