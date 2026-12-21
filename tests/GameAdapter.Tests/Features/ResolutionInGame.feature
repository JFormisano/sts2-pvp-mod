Feature: Resolution order in the in-game duel
  Block, then powers on yourself, then each player's attack chain in play order,
  then the death check, then end-of-turn effects.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario: Both attack chains run side by side
    When the turn is played out: Alice plays Strike and Bob plays Strike, Strike
    Then Alice has 68 HP
    And Bob has 74 HP

  Scenario: Block resolves first, even when played last
    When the turn is played out: Alice plays Strike and Bob plays Strike, Defend
    Then Alice has 74 HP
    And Bob has 79 HP

  Scenario Outline: Strength gained this turn counts for attacks played before or after it
    When the turn is played out: Alice plays <plays> and Bob plays nothing
    Then Bob has <hp> HP

    Examples:
      | plays           | hp |
      | Inflame, Strike | 72 |
      | Strike, Inflame | 72 |

  Scenario: Body Slam uses the block gained this turn
    When the turn is played out: Alice plays Body Slam, Defend, Defend and Bob plays nothing
    Then Bob has 70 HP

  Scenario: Bash then Strike benefits from Vulnerable, Strike then Bash does not
    When the turn is played out: Alice plays Bash, Strike and Bob plays nothing
    Then Bob has 63 HP

  Scenario: Strike then Bash
    When the turn is played out: Alice plays Strike, Bash and Bob plays nothing
    Then Bob has 66 HP
    And Bob has Vulnerable 2

  Scenario: A debuff put on you this turn does not shrink your attack this turn
    When the turn is played out: Alice plays Neutralize and Bob plays Strike
    Then Alice has 74 HP
    And Bob has 77 HP
    And Bob has Weak 1

  Scenario: Weak makes attacks smaller from the next turn
    Given the turn is played out: Alice plays Leg Sweep and Bob plays nothing
    When the turn is played out: Alice plays nothing and Bob plays Strike
    Then Alice has 76 HP

  Scenario: Poison ticks at the start of the next turn
    When the turn is played out: Alice plays Deadly Poison and Bob plays nothing
    Then Bob has 75 HP
    And Bob has Poison 4

  Scenario: Block clears at the start of the next turn
    When the turn is played out: Alice plays Defend and Bob plays nothing
    Then Alice has 0 block

  Scenario: Osty soaks unblocked damage aimed at Bob
    Given Bob has Osty with 20 HP
    When the turn is played out: Alice plays Strike and Bob plays nothing
    Then Bob has 80 HP
    And Bob's Osty has 14 HP

  Scenario: An area attack hits Osty directly and Bob's share is soaked as well
    Given Bob has Osty with 20 HP
    When the turn is played out: Alice plays Quake and Bob plays nothing
    Then Bob has 80 HP
    And Bob's Osty has 10 HP
