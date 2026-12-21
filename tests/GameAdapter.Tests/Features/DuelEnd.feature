Feature: Ending a duel
  A duel ends in a win, a loss or a draw. Duels start at full max HP and
  nothing that happens in them carries back into the run.

  Scenario: Win by knocking the opponent out
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    And Bob has 6 HP
    When the turn is played out: Alice plays Strike and Bob plays nothing
    Then Alice wins the duel
    And the screen is Over

  Scenario: Loss when Alice is knocked out
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    And Alice has 6 HP
    When the turn is played out: Alice plays nothing and Bob plays Strike
    Then Bob wins the duel

  Scenario: Both knocked out in the same resolution is a draw
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    And Alice has 6 HP
    And Bob has 6 HP
    When the turn is played out: Alice plays Strike and Bob plays Strike
    Then the duel is a draw
    And the screen is Over

  Scenario: Doom kills at end of turn and block does not help
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    And Bob has 20 HP
    When the turn is played out: Alice plays Doom 30 and Bob plays Defend, Defend
    Then Alice wins the duel

  Scenario: Duel damage does not carry back into the run
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    And Bob has 6 HP
    When the turn is played out: Alice plays Strike and Bob plays nothing
    Then Alice goes back to 40 HP in the run
    And Bob goes back to 40 HP in the run

  Scenario: A duel starts at full max HP whatever the run HP was
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP
    Then the duel started with 80 HP for Alice
    And Alice has 80 HP
    And Bob has 80 HP
