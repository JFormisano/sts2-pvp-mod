Feature: Debuff timing inside a turn
  A debuff you apply boosts only your own later hits this turn.
  A debuff your opponent applies on you counts from next turn.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Bash deals its damage and then applies Vulnerable
    Given Alice plays Bash on Bob
    When both players end turn
    Then Bob has 72 HP
    And Bob has 2 Vulnerable

  Scenario: Bash then Strike - Strike is boosted
    Given Alice plays Bash on Bob
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 63 HP

  Scenario: Strike then Bash - nothing is boosted
    Given Alice plays Strike on Bob
    And Alice plays Bash on Bob
    When both players end turn
    Then Bob has 66 HP

  Scenario: A debuff you apply does not boost the opponent's hits against the same target
    Given Alice plays Bash on Bob
    And Bob plays Strike on Alice
    When both players end turn
    Then Alice has 74 HP
    And Bob has 72 HP

  Scenario: Vulnerable on you boosts the opponent's hits only from next turn
    Given Alice plays Bash on Bob
    When both players end turn
    And Bob plays Strike on Alice
    And Alice plays Strike on Bob
    And both players end turn
    # Bob is Vulnerable (1 left after decay is not needed to check); Alice's Strike is x1.5
    Then Bob has 63 HP
    And Alice has 74 HP

  Scenario: Weak applied by the opponent this turn does not shrink your attacks this turn
    Given Alice plays Neutralize on Bob
    And Bob plays Strike on Alice
    When both players end turn
    Then Alice has 74 HP
    And Bob has 77 HP
    And Bob has 1 Weak

  Scenario: Weak shrinks your attacks starting next turn
    Given Alice plays Neutralize on Bob
    When both players end turn
    And Bob plays Strike on Alice
    And both players end turn
    # Weak x0.75 on 6 damage rounds down to 4
    Then Alice has 76 HP

  Scenario: A debuff-only skill joins the chain in play order
    Given Alice plays Strike on Bob
    And Alice plays Leg Sweep on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # Weak does not affect Alice's damage. Two Strikes at 6 each, no Vulnerable involved.
    Then Bob has 68 HP
    And Bob has 2 Weak

  Scenario: Vulnerable from a debuff-only skill boosts later hits in the same chain
    Given Alice plays Trip on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # Trip applies 2 Vulnerable and deals no damage. Strike 6 x1.5 = 9
    Then Bob has 71 HP

  Scenario: Vulnerable from a debuff-only skill played after the hit boosts nothing
    Given Alice plays Strike on Bob
    And Alice plays Trip on Bob
    When both players end turn
    Then Bob has 74 HP
