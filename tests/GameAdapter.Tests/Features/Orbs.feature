Feature: Defect orbs in a duel
  Orb damage and block ignore Strength, Weak and Vulnerable. End-of-turn passives still protect this turn.
  The opponent sees only the orbs held at the start of the turn.

  Background:
    Given an orb duel between Ann and Ben with 50 HP

  Scenario: Dualcast evokes Lightning twice and the change stays hidden until the turn resolves
    Given Ann starts the turn holding LIGHTNING_ORB
    When Ann casts Dualcast evoking for 8
    Then Ben has 50 HP in the orb duel
    When Ann passes the screen
    Then Ben sees the orbs LIGHTNING_ORB
    When Ben finishes the orb turn
    Then Ben has 34 HP in the orb duel

  Scenario: Frost's passive blocks the same turn's attack
    When Ann's Frost passive gives 2 block at the end of the turn
    And Ann passes the screen
    And Ben strikes for 6
    And Ben finishes the orb turn
    Then Ann has 46 HP in the orb duel

  Scenario: Lightning's passive is not raised by Strength or Vulnerable
    Given Ann has 3 Strength and Ben is Vulnerable in the orb duel
    When Ann's Lightning passive deals 3 at the end of the turn
    And Ann passes the screen
    And Ben finishes the orb turn
    Then Ben has 47 HP in the orb duel
