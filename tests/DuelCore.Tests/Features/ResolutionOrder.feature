Feature: Duel turn resolution order
  Both players plan at the same time. When both end turn, the turn resolves in a fixed order:
  1. block, 2. self powers, 3. attack chains (side by side, each in play order),
  4. death check, 5. end-of-turn effects (Doom) and end-of-turn powers.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Block is applied before any attack lands
    Given Alice plays Defend on herself
    And Alice plays Defend on herself
    And Bob plays Strike on Alice
    When both players end turn
    Then Alice has 80 HP
    And Alice has 4 block

  Scenario: Block is applied before attacks even when played after the attack
    Given Bob plays Strike on Alice
    And Alice plays Defend on herself
    And Alice plays Defend on herself
    When both players end turn
    Then Alice has 80 HP

  Scenario: Attacks only overflow block by the excess
    Given Alice plays Defend on herself
    And Bob plays Bludgeon on Alice
    When both players end turn
    Then Alice has 53 HP

  Scenario: Self powers are applied before attack chains
    Given Alice plays Inflame on herself
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 72 HP
    And Alice has Strength 2

  Scenario: Self power played after the attack still boosts the attack
    Given Alice plays Strike on Bob
    And Alice plays Inflame on herself
    When both players end turn
    Then Bob has 72 HP

  Scenario: Both chains resolve and neither player acts first
    Given Alice plays Strike on Bob
    And Bob plays Strike on Alice
    When both players end turn
    Then Alice has 74 HP
    And Bob has 74 HP
    And the duel has no winner yet

  Scenario: Each player's chain runs in that player's play order
    Given Alice plays Strike on Bob
    And Alice plays Bash on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # Strike 6, Bash 8 then Vulnerable, Strike 6 x1.5 = 9
    Then Bob has 57 HP
    And Bob has 2 Vulnerable

  Scenario: Playing the same cards in the other order gives a different result
    Given Alice plays Strike on Bob
    And Alice plays Strike on Bob
    And Alice plays Bash on Bob
    When both players end turn
    # 6 + 6 + 8, Vulnerable applied last so it boosts nothing
    Then Bob has 60 HP
    And Bob has 2 Vulnerable

  Scenario: Playing nothing is legal
    When both players end turn
    And the next turn starts
    Then Alice has 80 HP
    And Bob has 80 HP
    And it is turn 2
