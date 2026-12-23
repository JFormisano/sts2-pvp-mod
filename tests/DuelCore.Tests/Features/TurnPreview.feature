Feature: Turn preview
  While planning, a player sees what their own plays send at the opponent and the block they will have.
  Working it out changes nothing in the duel.

  Scenario: The damage total is one number before the opponent's block
    Given a preview duel where each fighter has 80 HP
    And the previewing player has 2 Strength
    When they preview a Bash
    And they preview a Strike for 6
    Then the damage total is 22

  Scenario: The total matches the HP lost when there is no hidden block
    Given a preview duel where each fighter has 80 HP
    When they preview a Bash
    And they preview a Strike for 6
    Then the damage total is 17
    And ending the turn with no opposing block takes 17 HP

  Scenario: Hidden block is not counted
    Given a preview duel where each fighter has 80 HP
    When they preview a Strike for 10
    Then the damage total is 10
    And ending the turn against 7 opposing block takes 3 HP

  Scenario: Previewing leaves the duel untouched
    Given a preview duel where each fighter has 80 HP
    And the previewing player has 3 Plating
    When they preview a Bash
    And they preview a Defend for 5
    Then the block number is 8
    And the duel's state hash is unchanged

  Scenario: Damage from earlier turns does not pile up
    Given a preview duel where each fighter has 80 HP
    When they preview a Strike for 10
    And the turn ends and the next one starts
    Then the damage total is 0
    When they preview a Strike for 6
    Then the damage total is 6
