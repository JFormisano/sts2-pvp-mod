Feature: Sudden death
  From turn 15 all damage is doubled. Every 3rd turn from turn 15 both players
  lose unblockable HP: 5 on turn 15, 10 on turn 18, 15 on turn 21, and so on.

  Background:
    Given a duel between Alice and Bob, each with 200 max HP

  Scenario Outline: Damage is normal before turn 15 and doubled from turn 15
    Given the duel is on turn <turn>
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has <hp> HP

    Examples:
      | turn | hp  |
      | 1    | 194 |
      | 13   | 194 |
      | 14   | 194 |
      | 16   | 188 |
      | 17   | 188 |

  Scenario Outline: Unblockable HP loss on every 3rd turn from turn 15
    Given the duel is on turn <turn>
    When both players end turn
    Then Alice has <hp> HP
    And Bob has <hp> HP

    Examples:
      | turn | hp  |
      | 14   | 200 |
      | 15   | 195 |
      | 16   | 200 |
      | 17   | 200 |
      | 18   | 190 |
      | 19   | 200 |
      | 21   | 185 |
      | 24   | 180 |

  Scenario: Sudden death HP loss ignores block
    Given the duel is on turn 15
    And Alice plays Defend on herself
    And Alice plays Defend on herself
    When both players end turn
    Then Alice has 195 HP
    And Bob has 195 HP

  Scenario: Doubled damage applies on top of Strength and Vulnerable
    Given the duel is on turn 16
    And Alice plays Bash on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # Bash 8 x2 = 16, Vulnerable, Strike 6 x1.5 = 9 x2 = 18
    Then Bob has 166 HP

  Scenario: Block is not doubled
    Given the duel is on turn 16
    And Alice plays Defend on herself
    And Bob plays Strike on Alice
    When both players end turn
    # 5 block vs 12 doubled damage = 7 through
    Then Alice has 193 HP

  Scenario: Sudden death can kill both players - draw
    Given the duel is on turn 15
    And Alice has 5 HP
    And Bob has 5 HP
    When both players end turn
    Then the duel is a draw

  Scenario: Sudden death can decide a duel
    Given the duel is on turn 15
    And Alice has 5 HP
    And Bob has 6 HP
    When both players end turn
    Then Bob wins the duel
