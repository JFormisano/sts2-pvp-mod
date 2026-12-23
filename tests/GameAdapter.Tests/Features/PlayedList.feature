Feature: The list of what the opponent played last turn
  Each player is shown the cards and potions the other played in the turn that
  last resolved, and never anything from the turn still being planned.

  Background:
    Given a played-list duel

  Scenario: Nothing shows until both have ended the turn
    When the first player ends a turn with Strike
    Then the second player's list is not there yet

  Scenario: The list still shows last turn while the next one is planned
    Given a turn in which the first player played Strike and the second played Defend
    When the first player ends a turn with Bash
    Then the second player's list reads "Strike"

  Scenario: Back-to-back repeats are one line in the order played
    Given a turn in which the first player played Shiv, Shiv, Defend, Shiv and the second played nothing
    Then the second player's list reads "Shiv x2, Defend, Shiv"

  Scenario: A relic acting between two copies does not split their line
    Given a turn in which the first player played Shiv, a relic, Shiv and the second played nothing
    Then the second player's list reads "Shiv x2"

  Scenario: Potions are listed and marked
    Given a turn in which the first player played Strike, FIRE_POTION and the second played nothing
    Then the second player's list reads "Strike, FIRE_POTION (potion)"

  Scenario: A turn with nothing played leaves the list empty
    Given a turn in which the first player played Strike and the second played nothing
    Then the first player's list is empty
