Feature: Friends hosting now
  The Join screen offers only friends whose Join button can work: waiting for an opponent, on our build.

  Background:
    Given our game is "0.111.1" with mod "0.4.0-abc"

  Scenario: A friend who is waiting on our build is listed
    Given my friend "Ada" is hosting for a Steam friend on game "0.111.1" mod "0.4.0-abc"
    When I open the Join screen
    Then the list shows "Ada"

  Scenario Outline: A friend on another build is left out
    Given my friend "Ada" is hosting for a Steam friend on game "<game>" mod "<mod>"
    When I open the Join screen
    Then the list is empty

    Examples:
      | game    | mod            |
      | 0.111.2 | 0.4.0-abc      |
      | 0.111.1 | 0.4.0-def      |
      | 0.111.1 | 0.4.0-abc-test |

  Scenario: A friend who is only playing, or hosting by IP, is left out
    Given my friend "Ada" is in the game without hosting for a Steam friend
    When I open the Join screen
    Then the list is empty

  Scenario: A friend hosting the game's own co-op is left out
    Given my friend "Ada" has a co-op lobby open
    When I open the Join screen
    Then the list is empty

  Scenario: Several hosts are listed by name
    Given my friend "zed" is hosting for a Steam friend on game "0.111.1" mod "0.4.0-abc"
    And my friend "Ada" is hosting for a Steam friend on game "0.111.1" mod "0.4.0-abc"
    And my friend "Bo" is in the game without hosting for a Steam friend
    When I open the Join screen
    Then the list shows "Ada, zed"
