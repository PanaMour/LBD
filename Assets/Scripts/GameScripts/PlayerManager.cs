using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Mirror;
using UnityEngine.UI;

public class PlayerManager : NetworkBehaviour
{
    public GameManager GameManager;
    public UIManager UIManager;

    public GameObject Canvas;
    public GameObject PlayerArea;
    public GameObject EnemyArea;
    public GameObject PlayerSlot1;
    public GameObject PlayerSlot2;
    public GameObject PlayerSlot3;
    public GameObject PlayerSlot4;
    public GameObject ActionSlot1;
    public GameObject ActionSlot2;
    public GameObject ActionSlot3;
    public GameObject ActionSlot4;
    public GameObject EnemySlot1;
    public GameObject EnemySlot2;
    public GameObject EnemySlot3;
    public GameObject EnemySlot4;
    public GameObject EnemyActionSlot1;
    public GameObject EnemyActionSlot2;
    public GameObject EnemyActionSlot3;
    public GameObject EnemyActionSlot4;
    public GameObject PlayerYard;
    public GameObject EnemyYard;
    public GameObject LabyrinthObjectPrefab;
    public List<GameObject> PlayerSockets = new List<GameObject>();
    public List<GameObject> EnemySockets = new List<GameObject>();
    public List<GameObject> PlayerActionSockets = new List<GameObject>();
    public List<GameObject> EnemyActionSockets = new List<GameObject>();

    private GameObject zoomCard;

    public GameObject Card;
    public GameObject Magic;
    public GameObject Action;

    public int CardsPlayed = 0;
    public bool IsMyTurn = false;

    // True on the attacking player's machine while the opponent decides on a
    // trap: every input (moves, attacks, card plays, menus, End Turn) waits.
    public static bool WaitingForTrapAnswer = false;

    // The computer-controlled player (CPU mode): a player on the host with no
    // real connection behind it. Its actions go through the same Server*
    // methods (and rule checks) a real player's commands use.
    public bool IsCpu => connectionToClient is BotConnectionToClient;
    public bool ServerHasDealtHand => serverDealtHand;
    public static bool IsCardOnField(GameObject card) => CardOnField(card);

    // ---- Server-side rule checks for card plays ----------------------------
    // Each player's screen already checks these; the host checks them again
    // so a lagging or out-of-date client can't summon twice, play out of turn,
    // or target something its screen thought was valid but isn't any more.
    [System.NonSerialized] int serverSummonsThisTurn;
    [System.NonSerialized] int serverTributeCredit;
    [System.NonSerialized] bool serverDrewThisTurn;
    [System.NonSerialized] bool serverDealtHand;
    // Extra draws a draw spell (Pot of Greed, Labyrinth Lootbox) has granted
    // this turn, on top of the normal once-per-turn draw.
    [System.NonSerialized] int serverSpellDraws;
    static readonly HashSet<uint> serverCardsOnField = new HashSet<uint>();   // monster cards the host summoned
    static readonly HashSet<uint> serverResolvedMagic = new HashSet<uint>();  // magic cards already used
    static readonly HashSet<uint> serverPositionChanged = new HashSet<uint>(); // battle position switched this turn
    // Labyrinth monsters just picked up from a treasure chest, waiting for
    // their owner to place them: a free Special Summon, so they skip the
    // once-per-turn and tribute rules. Only until the end of that turn, and
    // not once the card has gone to the hand instead.
    static readonly HashSet<uint> serverPickupSummons = new HashSet<uint>();
    // Start-of-turn traps (Honey Snare) whose owner hasn't answered yet: the
    // game waits for them, so the player whose turn it is can't act first.
    static readonly HashSet<uint> serverStartTrapPrompts = new HashSet<uint>();
    public static bool StartOfTurnTrapPending => serverStartTrapPrompts.Count > 0;

    // Card announcements (CardAnnouncement): each card is shown once. While an
    // activated trap is being shown, the game holds still.
    static readonly HashSet<uint> serverAnnounced = new HashSet<uint>();
    static float serverTrapRevealUntil;
    public static bool TrapRevealInProgress => NetworkServer.active && Time.time < serverTrapRevealUntil;
    const float TrapRevealTime = 1.7f;

    public void ServerAnnounce(GameObject card)
    {
        if (!NetworkServer.active || card == null) return;
        if (!serverAnnounced.Add(card.GetComponent<NetworkIdentity>().netId)) return;
        if (card.GetComponent<ThisAction>() != null) serverTrapRevealUntil = Time.time + TrapRevealTime;
        RpcAnnounceCard(card);
    }

    [ClientRpc]
    void RpcAnnounceCard(GameObject card)
    {
        // hasAuthority: this PlayerManager is this screen's own player
        CardAnnouncement.Show(card, hasAuthority);
    }

    // An attack answered by a trap: the battle waits until the trap has been
    // shown, so the announcement doesn't hide the fight.
    IEnumerator ResolveAfterReveal(LabyrinthObject attacker, GameObject defender, int trapId, GameObject trapCard)
    {
        yield return new WaitForSeconds(TrapRevealTime);
        if (attacker != null)
        {
            attacker.ServerEndTrapPause();
            if (defender != null) attacker.ServerResolveAttack(defender, true, trapId);
        }
        if (trapCard != null) RpcShowCard(trapCard, "PlayerDestroyed", 0);
    }

    static void ServerResetMatchBookkeeping()
    {
        serverRematchVotes.Clear();
        serverCardsOnField.Clear();
        serverResolvedMagic.Clear();
        serverPositionChanged.Clear();
        serverPickupSummons.Clear();
        serverStartTrapPrompts.Clear();
        serverAnnounced.Clear();
        serverTrapRevealUntil = 0f;
    }

    // ---- Rematch: once both players ask, the host restarts its game and the
    // other player rejoins automatically -- the same path as a normal first
    // join, so the new match starts completely fresh for both.
    static readonly HashSet<int> serverRematchVotes = new HashSet<int>();

    [Command]
    public void CmdRequestRematch()
    {
        if (!GameManager.IsGameOver) return;
        serverRematchVotes.Add(connectionToClient.connectionId);
        RpcRematchVote(connectionToClient == NetworkServer.localConnection);

        if (NetworkServer.connections.Count >= 2 && serverRematchVotes.Count >= NetworkServer.connections.Count)
        {
            serverRematchVotes.Clear();
            Debug.Log("[SERVER] Both players want a rematch: restarting the match.");
            RpcStartRematch();
            StartCoroutine(RestartHostSoon());
        }
    }

    // Short pause so the rematch message reaches the other player before the
    // host shuts its game down; the main menu then hosts again by itself.
    IEnumerator RestartHostSoon()
    {
        yield return new WaitForSeconds(0.5f);
        PlayerLP.staticLP = 4000;   // the new match must not start "already over"
        OpponentLP.staticLP = 4000;
        MainMenuController.AutoHost = true;
        NetworkManager.singleton.StopHost();
    }

    [ClientRpc]
    void RpcStartRematch()
    {
        if (NetworkServer.active) return; // the host restarts on its own
        PlayerLP.staticLP = 4000;   // the new match must not start "already over"
        OpponentLP.staticLP = 4000;
        MainMenuController.RejoinAddress = NetworkManager.singleton.networkAddress;
        MainMenuController.RejoinAttempts = 5;
        PlayAgain.ShowRematchStarting();
    }

    [ClientRpc]
    void RpcRematchVote(bool voterIsHost)
    {
        PlayAgain.OnRematchVote(voterIsHost);
    }

    // Null when the player behind this PlayerManager may act right now.
    string ServerTurnProblem()
    {
        if (GameManager.IsGameOver) return "the game is over";
        if (LabyrinthObject.AnyAttackAwaitingTrap()) return "waiting on a trap answer";
        bool callerIsHost = connectionToClient == NetworkServer.localConnection;
        if (callerIsHost != serverHostHasTurn) return "it is not this player's turn";
        return null;
    }

    bool OwnedByCaller(GameObject obj)
    {
        NetworkIdentity ni = obj != null ? obj.GetComponent<NetworkIdentity>() : null;
        return ni != null && ni.connectionToClient == connectionToClient;
    }

    static bool CardOnField(GameObject card)
    {
        NetworkIdentity ni = card != null ? card.GetComponent<NetworkIdentity>() : null;
        ThisCard tc = card != null ? card.GetComponent<ThisCard>() : null;
        return ni != null && tc != null && !tc.beInGraveyard && serverCardsOnField.Contains(ni.netId);
    }

    bool ServerReject(string action, string why)
    {
        if (why == null) return false;
        Debug.Log("[SERVER] " + action + " rejected: " + why + ".");
        return true;
    }

    // A refused card play: the card goes back into the player's hand (it
    // was never shown to the opponent) and any follow-up targeting is dropped.
    [TargetRpc]
    public void TargetReturnToHand(NetworkConnection target, GameObject card)
    {
        if (card == null) return;
        Debug.Log("The host refused that play; the card returns to your hand.");
        ReturnCardToHandLocal(card);
    }

    // Puts a card that was on its way to the field back into this player's
    // hand and drops any follow-up targeting (refused play, or a summon left
    // unfinished when the turn ended).
    void ReturnCardToHandLocal(GameObject card)
    {

        GameObject handAnchor = GameObject.Find("Hand_Anchor");
        if (handAnchor != null)
        {
            card.transform.SetParent(handAnchor.transform);
            card.transform.localScale = new Vector3(0.001f, 0.001f, 0.001f);
            card.transform.localPosition = Vector3.zero;
            card.transform.localRotation = Quaternion.identity;
        }

        ThisCard tc = card.GetComponent<ThisCard>();
        if (tc != null) { tc.summoned = false; nomoresummons = false; }
        ThisMagic tm = card.GetComponent<ThisMagic>();
        if (tm != null) tm.activated = false;
        DragDrop dd = card.GetComponent<DragDrop>();
        if (dd != null) dd.ResetForHand();

        if (tempCard == card) { tempCard = null; tempSlot = null; tempTributeVictim = null; }
        if (activeUIBox != null) Destroy(activeUIBox);
        isTargeting = false;
        activeMonsterEffectCard = null;
        pendingMonsterEffect = null;

        GridBehavior gb = FindGridBehavior();
        if (gb != null) { gb.CancelSummonZone(); gb.ResetTileColors(); }
    }
    public bool nomoresummons = false;
    public bool hasDrawnInitialHand = false;
    public bool hasDrawnThisTurn = false;
    public int MonstersPlayed = 0;

    private List<GameObject> cards = new List<GameObject>();

    public GameObject ConfirmationBoxPrefab;
    private GameObject tempCard;
    private GameObject tempSlot;
    private GameObject tempTributeVictim;
    private GameObject activeUIBox;

    public GameObject GraveyardInspectorPanelPrefab;
    public GameObject GraveyardCardTilePrefab;
    private GameObject activeGraveyardPanel;

    public GameObject TreasureChestPrefab;
    public Color TreasureTileColor = Color.yellow;

    public bool isTargeting = false;
    public bool isTargetingTile = false;
    public LabyrinthObject teleportMonsterCandidate;
    public bool sprintBoostActive = false;
    public GameObject sprintBoostTarget = null;
    // Server's own record of this player's Sprint Boost monster this turn:
    // until the turn ends, it is the only one of their monsters that may move
    // or attack (LabyrinthObject.ServerSprintBlocks).
    [System.NonSerialized] public GameObject serverSprintMonster;
    public GameObject activeMagicCard;
    public MagicTargetType currentTargetCriteria;
    public int pendingSlotIndex;
    public GameObject activeMonsterEffectCard;
    public string pendingMonsterEffect;
    private LabyrinthObject pendingSwapFirst; // Shy Magician: first of the two monsters picked to swap
    [SyncVar] public bool honeySnareActive = false;
    public bool isTargetingDiscard = false;
    public GameObject pendingAttacker;
    public GameObject pendingDefender;
    public GameObject pendingTrap;

    public override void OnStartClient()
    {
        base.OnStartClient();
        // The host sees the other player arrive: they move first.
        if (!isLocalPlayer && NetworkServer.active) TurnBanner.Show(false);

        Canvas = GameObject.Find("Main Canvas");
        GameManager = GameObject.Find("GameManager").GetComponent<GameManager>();

        UIManager = GameObject.Find("UIManager").GetComponent<UIManager>();

        PlayerArea = GameObject.Find("Hand_Anchor");
        EnemyArea = GameObject.Find("EnemyArea");
        // The opponent's hand: spread out along the top of the screen like
        // your own hand is along the bottom.
        if (EnemyArea != null && EnemyArea.GetComponent<HandLayout>() == null) EnemyArea.AddComponent<HandLayout>();
        HoneyGround.Ensure(); // honey on the floor while Honey Snare is active
        DeckCounter.Ensure(); // "Deck: N" next to each LP icon
        MatchStats.Ensure();  // the stats table on the match-end screen
        PlayerYard = GameObject.Find("PlayerYard");
        EnemyYard = GameObject.Find("EnemyYard");

        PlayerSlot1 = GameObject.Find("PlayerSlot1");
        PlayerSlot2 = GameObject.Find("PlayerSlot2");
        PlayerSlot3 = GameObject.Find("PlayerSlot3");
        PlayerSlot4 = GameObject.Find("PlayerSlot4");
        ActionSlot1 = GameObject.Find("ActionSlot1");
        ActionSlot2 = GameObject.Find("ActionSlot2");
        ActionSlot3 = GameObject.Find("ActionSlot3");
        ActionSlot4 = GameObject.Find("ActionSlot4");
        EnemySlot1 = GameObject.Find("EnemySlot1");
        EnemySlot2 = GameObject.Find("EnemySlot2");
        EnemySlot3 = GameObject.Find("EnemySlot3");
        EnemySlot4 = GameObject.Find("EnemySlot4");
        EnemyActionSlot1 = GameObject.Find("EnemyActionSlot1");
        EnemyActionSlot2 = GameObject.Find("EnemyActionSlot2");
        EnemyActionSlot3 = GameObject.Find("EnemyActionSlot3");
        EnemyActionSlot4 = GameObject.Find("EnemyActionSlot4");

        PlayerSockets.Add(PlayerSlot1);
        PlayerSockets.Add(PlayerSlot2);
        PlayerSockets.Add(PlayerSlot3);
        PlayerSockets.Add(PlayerSlot4);
        EnemySockets.Add(EnemySlot1);
        EnemySockets.Add(EnemySlot2);
        EnemySockets.Add(EnemySlot3);
        EnemySockets.Add(EnemySlot4);
        PlayerActionSockets.Add(ActionSlot1);
        PlayerActionSockets.Add(ActionSlot2);
        PlayerActionSockets.Add(ActionSlot3);
        PlayerActionSockets.Add(ActionSlot4);
        EnemyActionSockets.Add(EnemyActionSlot1);
        EnemyActionSockets.Add(EnemyActionSlot2);
        EnemyActionSockets.Add(EnemyActionSlot3);
        EnemyActionSockets.Add(EnemyActionSlot4);

        if (isClientOnly)
        {
            IsMyTurn = true;
            UIManager.updateEndButtonColourMagenta();
            nomoresummons = false;
        }
    }

    // ---- the player's deck ----
    // Each player plays their own 20-30 card deck (see Decks). The server keeps
    // it shuffled here and every draw takes the top card. Having to draw from
    // an empty deck loses the duel.

    [System.NonSerialized] List<int> serverDeck;
    [SyncVar] public int deckCount = -1; // cards left (shown on both screens); -1 = not set yet

    [Command]
    void CmdRegisterDeck(int[] cards)
    {
        ServerSetDeck(cards);
    }

    // Sets this player's deck for the match (once). An illegal deck -- e.g. from
    // a modified game -- is replaced by the starter deck.
    public void ServerSetDeck(int[] cards)
    {
        if (!NetworkServer.active || serverDeck != null) return;
        string problem = Decks.Problem(cards);
        if (problem != null)
        {
            Debug.Log("[SERVER] Deck refused (" + problem + "): using the starter deck.");
            cards = Decks.Starter;
        }
        serverDeck = new List<int>(cards);
        for (int i = serverDeck.Count - 1; i > 0; i--) // shuffle
        {
            int j = Random.Range(0, i + 1);
            int tmp = serverDeck[i]; serverDeck[i] = serverDeck[j]; serverDeck[j] = tmp;
        }
        deckCount = serverDeck.Count;
    }

    // Draws the top card into this player's hand; false if the deck was empty
    // (which loses the duel).
    bool ServerDrawFromDeck()
    {
        if (serverDeck == null) ServerSetDeck(Decks.Starter);
        if (serverDeck.Count == 0)
        {
            ServerDeckOut();
            return false;
        }
        int code = serverDeck[serverDeck.Count - 1];
        serverDeck.RemoveAt(serverDeck.Count - 1);
        deckCount = serverDeck.Count;

        GameObject prefab;
        switch (Decks.KindOf(code))
        {
            case Decks.MonsterKind: prefab = Card; Card.GetComponent<ThisCard>().thisId = Decks.IdOf(code); break;
            case Decks.MagicKind: prefab = Magic; Magic.GetComponent<ThisMagic>().thisId = Decks.IdOf(code); break;
            default: prefab = Action; Action.GetComponent<ThisAction>().thisId = Decks.IdOf(code); break;
        }
        GameObject card = Instantiate(prefab, new Vector2(0, 0), Quaternion.identity);
        NetworkServer.Spawn(card, connectionToClient);
        RpcShowCard(card, "Dealt", 0);
        return true;
    }

    // Had to draw from an empty deck: this player loses.
    void ServerDeckOut()
    {
        if (GameManager.IsGameOver) return;
        Debug.Log("[SERVER] Deck out: a player had no card to draw.");
        RpcDeckOut();
        float lp = connectionToClient == NetworkServer.localConnection ? PlayerLP.staticLP : OpponentLP.staticLP;
        RpcGMChangeLP(Mathf.CeilToInt(lp), 0); // their LP to 0: the normal game-over path
    }

    [ClientRpc]
    void RpcDeckOut()
    {
        MatchStats.DeckOut(hasAuthority);
        TurnBanner.ShowText(hasAuthority ? "YOU RAN OUT OF CARDS" : "OPPONENT RAN OUT OF CARDS", new Color(1f, 0.45f, 0.4f));
    }

    IEnumerator DealFiveCards()
    {
        for (int i = 0; i < 5; i++)
        {
            yield return new WaitForSeconds(1);
            if (!ServerDrawFromDeck()) yield break;
        }
    }

    IEnumerator DrawCard()
    {
        yield return new WaitForSeconds(1);
        ServerDrawFromDeck();
    }

    public void OnDrawPhaseClicked()
    {
        if (!hasAuthority || !IsMyTurn || hasDrawnThisTurn || WaitingForTrapAnswer) return;

        if (!hasDrawnInitialHand)
        {
            CmdDealCards();
            hasDrawnInitialHand = true;
        }
        else
        {
            CmdDrawCard();
        }

        hasDrawnThisTurn = true;
    }

    public void Update()
    {
        if (!hasAuthority) return;
        if (!IsMyTurn && !isTargetingDiscard) return;
        if (WaitingForTrapAnswer) return;

        if (Input.GetMouseButtonDown(1))

            if (Input.GetMouseButtonDown(1))
        {
            if (isTargeting) CancelTargeting();
            if (isTargetingTile) CancelTileTargeting();
            if (isTargetingDiscard)
            {
                CmdAnswerTrapPrompt(false, pendingTrap, pendingAttacker, pendingDefender);
                isTargetingDiscard = false;
                pendingTrap = null; pendingAttacker = null; pendingDefender = null;
            }
            return;
        }

        if (Input.GetMouseButtonDown(0))
        {
            if (isTargetingDiscard)
            {
                Ray rayDiscard = Camera.main.ScreenPointToRay(Input.mousePosition);
                RaycastHit[] discardHits = Physics.RaycastAll(rayDiscard);

                bool clickedValidCard = false;

                foreach (RaycastHit hit in discardHits)
                {
                    NetworkIdentity netId = hit.collider.GetComponentInParent<NetworkIdentity>();

                    if (netId != null && netId.hasAuthority)
                    {
                        if (netId.transform.parent != null && netId.transform.parent.name == "Hand_Anchor")
                        {
                            CmdResolveEchoOfSilence(netId.gameObject, pendingTrap, pendingAttacker, pendingDefender);

                            isTargetingDiscard = false;
                            pendingTrap = null; pendingAttacker = null; pendingDefender = null;
                            clickedValidCard = true;
                            break;
                        }
                    }
                }

                if (!clickedValidCard)
                {
                    Debug.Log("Please click a valid card in your hand to discard, or right-click to cancel.");
                }

                return;
            }
            if (GameManager.IsGameOver) return;

            LabyrinthObject attackingUnit = null;
            LabyrinthObject[] allUnits = FindObjectsOfType<LabyrinthObject>();

            foreach (var unit in allUnits)
            {
                if (unit.hasAuthority && unit.waitingToAttack)
                {
                    attackingUnit = unit;
                    break;
                }
            }

            Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            RaycastHit[] hits = Physics.RaycastAll(ray);

            if (isTargetingTile)
            {
                foreach (RaycastHit hit in hits)
                {
                    GridStat targetTileCandidate = hit.collider.GetComponent<GridStat>();
                    if (targetTileCandidate == null) targetTileCandidate = hit.collider.GetComponentInParent<GridStat>();

                    if (targetTileCandidate != null && teleportMonsterCandidate != null)
                    {
                        GridStat monsterTile = teleportMonsterCandidate.GetComponentInParent<GridStat>();

                        if (monsterTile != null)
                        {
                            GridBehavior tpGrid = FindGridBehavior();
                            if (targetTileCandidate.x == monsterTile.x && Mathf.Abs(targetTileCandidate.y - monsterTile.y) > 0 && Mathf.Abs(targetTileCandidate.y - monsterTile.y) <= 3
                                && (tpGrid == null || !tpGrid.IsEnemyBaseSquare(teleportMonsterCandidate, targetTileCandidate.x, targetTileCandidate.y)))
                            {
                                if (targetTileCandidate.GetComponentInChildren<LabyrinthObject>() == null)
                                {
                                    CmdTeleportMonster(activeMagicCard, teleportMonsterCandidate.gameObject, targetTileCandidate.gameObject.name);
                                    CancelTileTargeting();
                                }
                                else
                                {
                                    Debug.Log("Tile is occupied!");
                                }
                            }
                            else
                            {
                                Debug.Log("Invalid Teleport Tile!");
                            }
                        }
                        return;
                    }
                    else if (activeMagicCard != null && activeMagicCard.GetComponent<ThisMagic>().id == 21)
                    {
                        if (targetTileCandidate.GetComponentInChildren<LabyrinthObject>() == null)
                        {
                            CmdSetFatalSquare(targetTileCandidate.gameObject.name);
                            CancelTileTargeting();
                        }
                        return;
                    }
                }
                return;
            }

            if (isTargeting)
            {
                foreach (RaycastHit hit in hits)
                {
                    if (pendingMonsterEffect == "Aetherwing")
                    {
                        ThisMagic targetMagic = hit.collider.GetComponent<ThisMagic>();
                        if (targetMagic == null) targetMagic = hit.collider.GetComponentInParent<ThisMagic>();

                        if (targetMagic != null && IsInActionZone(targetMagic.transform))
                        {
                            if (!targetMagic.hasAuthority)
                            {
                                CmdOpponentDestroyCard(targetMagic.gameObject, 0);
                                Debug.Log("Aetherwing Butterfly destroyed an enemy spell!");

                                CancelTargeting();
                                return;
                            }
                            else
                            {
                                Debug.Log("Invalid Target: You must select an ENEMY magic card!");
                            }
                            continue;
                        }

                        ThisAction targetAction = hit.collider.GetComponent<ThisAction>();
                        if (targetAction == null) targetAction = hit.collider.GetComponentInParent<ThisAction>();

                        if (targetAction != null && IsInActionZone(targetAction.transform))
                        {
                            if (!targetAction.hasAuthority)
                            {
                                CmdOpponentDestroyCard(targetAction.gameObject, 0);
                                Debug.Log("Aetherwing Butterfly destroyed an enemy action card!");

                                CancelTargeting();
                                return;
                            }
                            else
                            {
                                Debug.Log("Invalid Target: You must select an ENEMY action card!");
                            }
                        }
                        continue;
                    }
                    LabyrinthObject targetCandidate = hit.collider.GetComponent<LabyrinthObject>();
                    if (targetCandidate == null) targetCandidate = hit.collider.GetComponentInParent<LabyrinthObject>();

                    if (targetCandidate != null)
                    {
                        if (activeMagicCard != null)
                        {
                            if (CheckTargetValidity(activeMagicCard, targetCandidate, currentTargetCriteria))
                            {
                                if (currentTargetCriteria == MagicTargetType.UnmovedAlly)
                                {
                                    isTargeting = false;
                                    isTargetingTile = true;
                                    teleportMonsterCandidate = targetCandidate;

                                    // Clear the "valid ally monster" highlight
                                    // from the picking-a-monster phase before
                                    // switching to the destination-tile
                                    // highlight, otherwise the two overlap.
                                    foreach (LabyrinthTile t in FindObjectsOfType<LabyrinthTile>())
                                        if (t.isHighlighted) t.StopGlowBlock();

                                    HighlightTeleportTiles(targetCandidate);
                                    Debug.Log("Teleport: choose a lit square in the same column (up to 3 squares up or down).");
                                    return;
                                }

                                CmdExecuteMagicEffect(activeMagicCard, targetCandidate.gameObject, pendingSlotIndex);
                                CancelTargeting();
                            }
                            else Debug.Log("Invalid Target selected.");
                            return;
                        }

                        else if (activeMonsterEffectCard != null)
                        {
                            if (pendingMonsterEffect == "ShadowImp")
                            {
                                if (IsValidMonsterEffectTarget("ShadowImp", activeMonsterEffectCard, targetCandidate))
                                {
                                    CmdApplyTempAtk(targetCandidate.card, 200);
                                    CancelTargeting();
                                }
                                else
                                {
                                    Debug.Log("Invalid Target: Shadow Imp can only target a DARK attribute monster!");
                                }
                            }
                            else if (pendingMonsterEffect == "Rattlesnake")
                            {
                                if (IsValidMonsterEffectTarget("Rattlesnake", activeMonsterEffectCard, targetCandidate))
                                {
                                    GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
                                    if (gridGen != null)
                                    {
                                        // Drop the target highlight before lighting the
                                        // squares it can be moved to.
                                        CancelTargeting();
                                        gridGen.GetComponent<GridBehavior>().ShowPossiblePaths(targetCandidate.gameObject, 3);
                                        Debug.Log("Rattlesnake: choose a lit square to move it to.");
                                    }
                                }
                            }
                            else if (pendingMonsterEffect == "FrostWraith")
                            {
                                if (IsValidMonsterEffectTarget("FrostWraith", activeMonsterEffectCard, targetCandidate))
                                {
                                    CmdTributeFrostWraith(activeMonsterEffectCard, targetCandidate.gameObject);
                                    CancelTargeting();
                                }
                                else
                                {
                                    Debug.Log("Invalid Target: You must select a monster inside a Card Base!");
                                }
                            }
                            else if (pendingMonsterEffect == "ShyMagician")
                            {
                                if (!IsValidMonsterEffectTarget("ShyMagician", activeMonsterEffectCard, targetCandidate))
                                {
                                    Debug.Log("Invalid Target: You must select one of YOUR Mage-type monsters!");
                                }
                                else if (pendingSwapFirst == null)
                                {
                                    pendingSwapFirst = targetCandidate;
                                    Debug.Log("Shy Magician: Select the second Mage-type monster to swap with!");
                                }
                                else if (pendingSwapFirst == targetCandidate)
                                {
                                    Debug.Log("Invalid Target: Select a DIFFERENT monster for the second target!");
                                }
                                else
                                {
                                    CmdSwapMonsterPositions(activeMonsterEffectCard, pendingSwapFirst.gameObject, targetCandidate.gameObject);
                                    pendingSwapFirst = null;
                                    CancelTargeting();
                                }
                            }
                            else if (pendingMonsterEffect == "SpiritTribute")
                            {
                                if (!IsValidMonsterEffectTarget("SpiritTribute", activeMonsterEffectCard, targetCandidate))
                                {
                                    bool isLabyrinthSpirit = activeMonsterEffectCard.GetComponent<ThisCard>().id == 35;
                                    string need = isLabyrinthSpirit ? "one of YOUR monsters" : "one of YOUR matching-attribute monsters";
                                    Debug.Log("Invalid Target: You must select " + need + "!");
                                }
                                else
                                {
                                    CmdGrantWallwalk(activeMonsterEffectCard, targetCandidate.gameObject);
                                    CancelTargeting();
                                }
                            }
                            return;
                        }
                    }
                }
                return;
            }
            LabyrinthObject clickedMonster = null;
            GridStat clickedTile = null;

            foreach (RaycastHit hit in hits)
            {
                GameObject obj = hit.collider.gameObject;

                if (obj.GetComponent<ThisCard>() != null || obj.GetComponent<ThisMagic>() != null)
                {
                    continue;
                }

                if (clickedMonster == null)
                {
                    clickedMonster = obj.GetComponent<LabyrinthObject>();
                    if (clickedMonster == null) clickedMonster = obj.GetComponentInParent<LabyrinthObject>();
                }

                if (clickedTile == null)
                {
                    clickedTile = obj.GetComponent<GridStat>();
                    if (clickedTile == null) clickedTile = obj.GetComponentInParent<GridStat>();
                }
            }

            if (attackingUnit != null)
            {
                if (sprintBoostActive && attackingUnit.gameObject != sprintBoostTarget)
                {
                    Debug.Log("Sprint Boost restriction: Other monsters cannot attack!");
                    attackingUnit.waitingToAttack = false;
                    return;
                }

                // Only the highlighted targets count. waitingToAttack is a local
                // flag (the server's copy is a different object for the joining
                // player), so it is cleared here once the choice is made.
                GridBehavior attackGrid = FindGridBehavior();
                if (attackGrid != null && clickedMonster != null && attackGrid.CanAttackMonster(attackingUnit, clickedMonster))
                {
                    attackingUnit.CmdAttackMonster(clickedMonster.gameObject);
                }
                else if (attackGrid != null && clickedMonster == null && clickedTile != null
                    && attackGrid.IsAttackableBaseTile(attackingUnit, clickedTile.x, clickedTile.y))
                {
                    attackingUnit.CmdDirectAttack();
                }
                else
                {
                    Debug.Log("Attack skipped. Continuing turn.");
                }
                attackingUnit.waitingToAttack = false;

                GameObject grid = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
                if (grid != null) grid.GetComponent<GridBehavior>().ResetTileColors();

                return;
            }

            if (clickedMonster != null && clickedMonster.hasAuthority)
            {
                if (sprintBoostActive && clickedMonster.gameObject != sprintBoostTarget)
                {
                    Debug.Log("Sprint Boost restriction: Other monsters cannot move!");
                    return;
                }

                if (clickedMonster.isImmobile)
                {
                    Debug.Log($"{clickedMonster.name} is Immobile and cannot move!");
                    return;
                }

                clickedMonster.ObjectToMove();
                return;
            }

            if (clickedTile != null)
            {
                GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
                if (gridGen != null)
                {
                    gridGen.GetComponent<GridBehavior>().OnTileClicked(clickedTile.x, clickedTile.y);
                }
            }
        }
    }
    public override void OnStartServer()
    {
        if (connectionToClient == NetworkServer.localConnection)
        {
            serverHostHasTurn = false;
            serverTurnNumber = 0;
            ServerResetMatchBookkeeping();
            if (CpuPlayer.Requested) StartCoroutine(CpuPlayer.SpawnWhenReady());
            treasureRespawnCountdown = 0;
            UIManager.treasureCountdown = 0;
            ServerSpawnTreasure();
        }
    }

    // The host rolls the starting maze in GridBehavior.Start; a joining
    // client built its grid from the scene's authored reference layout, so it
    // asks the server for the real one here.
    public override void OnStartLocalPlayer()
    {
        base.OnStartLocalPlayer();
        MainMenuController.RejoinAddress = null; // joined: a pending rematch rejoin is done
        CmdRegisterDeck(Decks.ActiveDeck()); // the deck chosen in the Deck Builder (or the starter deck)
        if (isClientOnly) TurnBanner.Show(true); // the joining player moves first
        WaitingForTrapAnswer = false; // a new match never starts frozen
        if (isClientOnly) CmdRequestMazeLayout();
    }

    GridBehavior FindGridBehavior()
    {
        GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
        return gridGen != null ? gridGen.GetComponent<GridBehavior>() : null;
    }

    [Command]
    void CmdRequestMazeLayout()
    {
        GridBehavior gb = FindGridBehavior();
        if (gb != null && gb.CurrentServerLayout != null)
            TargetApplyMazeLayout(connectionToClient, gb.CurrentServerLayout);
    }

    [TargetRpc]
    void TargetApplyMazeLayout(NetworkConnection target, int[] layout)
    {
        GridBehavior gb = FindGridBehavior();
        if (gb != null) gb.ApplyMazeLayout(layout);
    }

    // Labyrinth Morph: the server rolls a new interior and every machine
    // (host included) applies it to its own tiles.
    [Command]
    public void CmdRegenerateLabyrinth()
    {
        ServerRegenerateLabyrinth();
    }

    public void ServerRegenerateLabyrinth()
    {
        if (!NetworkServer.active) return;
        GridBehavior gb = FindGridBehavior();
        if (gb != null) RpcApplyMazeLayout(gb.RegenerateServerLayout());
    }

    [ClientRpc]
    void RpcApplyMazeLayout(int[] layout)
    {
        GridBehavior gb = FindGridBehavior();
        if (gb != null) gb.ApplyMazeLayout(layout);
    }

    // Floods the labyrinth from the caster's own Card Base (host = row 0,
    // joining player = the far row) for `turns` turn changes.
    [Command]
    public void CmdFloodLabyrinth(int reach, int turns)
    {
        GridBehavior gb = FindGridBehavior();
        if (gb == null) return;
        int baseY = connectionToClient == NetworkServer.localConnection ? 0 : gb.rows - 1;
        ServerFlood(gb, gb.BaseRowCells(baseY), reach, turns);
    }

    // Flood property: summoning the monster floods the labyrinth from its square.
    const int FloodMonsterReach = 5;
    const int FloodMonsterTurns = 3;

    void ServerFlood(GridBehavior gb, int[] seeds, int reach, int turns)
    {
        if (!NetworkServer.active) return;
        gb.ComputeFlood(seeds, reach, out int[] cells, out int[] steps);
        gb.floodTurnsLeft = Mathf.Max(gb.floodTurnsLeft, turns);
        RpcApplyFlood(cells, steps);
        ServerDrownFireMonsters(gb, cells);
    }

    // Fire monsters caught by the incoming water are destroyed, unless they
    // are standing on a Card Base row. Not [Server]-attributed (see the
    // weaver note on ServerResolveAttack), so it guards manually.
    void ServerDrownFireMonsters(GridBehavior gb, int[] cells)
    {
        if (!NetworkServer.active) return;

        foreach (int cell in cells)
        {
            int x = cell / gb.rows, y = cell % gb.rows;
            if (y == 0 || y == gb.rows - 1 || gb.gridArray[x, y] == null) continue;

            LabyrinthObject monster = gb.gridArray[x, y].GetComponentInChildren<LabyrinthObject>();
            if (monster == null || monster.card == null) continue;
            ThisCard c = monster.card.GetComponent<ThisCard>();
            if (c == null || !c.currentAttributes.Contains(Attribute.Fire)) continue;

            bool mine = monster.connectionToClient == connectionToClient;
            RpcShowCard(monster.card, mine ? "PlayerDestroyed" : "OpponentDestroyed", 0);
            monster.ServerDestroyWithVanish();
        }
    }

    [ClientRpc]
    void RpcApplyFlood(int[] cells, int[] steps)
    {
        GridBehavior gb = FindGridBehavior();
        if (gb != null) gb.ApplyFlood(cells, steps);
    }

    [ClientRpc]
    void RpcClearFlood()
    {
        GridBehavior gb = FindGridBehavior();
        if (gb != null) gb.ClearFlood();
    }

    [Command]
    public void CmdDealCards()
    {
        ServerDealOpeningHand();
    }

    // Server-side draw actions (the commands above/below, and the CPU player).
    public void ServerDealOpeningHand()
    {
        if (!NetworkServer.active) return;
        if (QueueDrawUntilCalm(true)) return;
        if (ServerReject("Opening hand", ServerTurnProblem() ?? (serverDealtHand || serverDrewThisTurn ? "already drawn" : null))) return;
        serverDealtHand = true;
        serverDrewThisTurn = true;
        StartCoroutine(DealFiveCards());
        RpcGMChangeState("Draw Card");
    }

    // A draw asked for while a trap is being answered or shown (e.g. the
    // opponent's Honey Snare springing as this turn starts) waits for it and
    // then happens, instead of being refused: the player's screen has already
    // marked its draw as done and wouldn't let them ask again.
    bool serverDrawQueued;

    bool QueueDrawUntilCalm(bool openingHand)
    {
        if (serverDrawQueued || ServerTurnProblem() != "waiting on a trap answer") return false;
        serverDrawQueued = true;
        StartCoroutine(DrawWhenCalm(openingHand));
        return true;
    }

    IEnumerator DrawWhenCalm(bool openingHand)
    {
        while (LabyrinthObject.AnyAttackAwaitingTrap() && !GameManager.IsGameOver)
            yield return new WaitForSeconds(0.2f);
        serverDrawQueued = false;
        if (openingHand) ServerDealOpeningHand(); else ServerDrawCard(); // checked again (still their turn?)
    }

    [Command]
    public void CmdDrawCard()
    {
        ServerDrawCard();
    }

    public void ServerDrawCard()
    {
        if (!NetworkServer.active) return;
        if (QueueDrawUntilCalm(false)) return;
        if (serverDrewThisTurn && serverSpellDraws > 0 && ServerTurnProblem() == null)
        {
            serverSpellDraws--; // a draw spell's card
            StartCoroutine(DrawCard());
            return;
        }
        if (ServerReject("Draw", ServerTurnProblem() ?? (serverDrewThisTurn ? "already drew this turn" : null))) return;
        serverDrewThisTurn = true;
        StartCoroutine(DrawCard());
        RpcGMChangeState("Action Phase");
    }

    [Command]
    public void CmdFiveCardHand(GameObject card)
    {
        NetworkServer.Spawn(card, connectionToClient);
        RpcShowCard(card, "Dealt", 0);
    }

    bool HasValidTargets(MagicTargetType type)
    {
        if (type == MagicTargetType.None || type == MagicTargetType.EmptySquare) return true;

        LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();

        if (type == MagicTargetType.AnyEnemy || type == MagicTargetType.EnemyAttack || type == MagicTargetType.EnemyDefense)
        {
            foreach (var m in allMonsters)
            {
                if (!m.hasAuthority) 
                {
                    if (type == MagicTargetType.AnyEnemy) return true;
                    if (type == MagicTargetType.EnemyAttack && m.attackMode) return true;
                    if (type == MagicTargetType.EnemyDefense && !m.attackMode) return true;
                }
            }
            return false;
        }

        if (type == MagicTargetType.AnyAlly || type == MagicTargetType.UnmovedAlly)
        {
            foreach (var m in allMonsters)
            {
                if (m.hasAuthority)
                {
                    if (type == MagicTargetType.AnyAlly) return true;
                    if (type == MagicTargetType.UnmovedAlly && !m.hasMovedThisTurn) return true;
                }
            }
            return false;
        }

        if (type == MagicTargetType.AnyUnit) return allMonsters.Length > 0;

        return true;
    }

    public void PlayMagicCard(GameObject card, int index)
    {
        ThisMagic magicScript = card.GetComponent<ThisMagic>();

        if (magicScript != null)
        {
            if (!HasValidTargets(magicScript.targetType))
            {
                Debug.Log("Cannot activate: No valid targets on the board!");
                DragDrop dd = card.GetComponent<DragDrop>();
                if (dd != null) dd.ReturnToHand();
                return;
            }

            CmdPlayCard(card, index);

            card.transform.SetParent(PlayerActionSockets[index].transform, true);
            card.transform.localPosition = new Vector3(0, 1.0f, 0);
            card.transform.localScale = new Vector3(0.01f, 0.0075f, 0.01f);
            card.transform.localRotation = Quaternion.Euler(90, 0, 0);

            if (magicScript.targetType == MagicTargetType.EmptySquare)
            {
                isTargetingTile = true;
                activeMagicCard = card;
                pendingSlotIndex = index;

                GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
                if (gridGen != null)
                {
                    foreach (Transform child in gridGen.transform)
                    {
                        GridStat tile = child.GetComponent<GridStat>();
                        if (tile != null && child.GetComponentInChildren<LabyrinthObject>() == null)
                        {
                            Renderer r = child.GetComponentInChildren<Renderer>();
                            if (r != null) r.material.color = Color.yellow;
                        }
                    }
                }
                Debug.Log("Fatal Square: Select an empty square on the grid!");
                return;
            }

            if (magicScript.targetType != MagicTargetType.None)
            {
                pendingSlotIndex = index;
                StartTargetingMode(card, magicScript.targetType);
                return;
            }

            magicScript.Activate();
        }
        else
        {
            CmdPlayCard(card, index);
        }
    }

    public void PlayActionCard(GameObject card, int index)
    {
        ThisAction actionScript = card.GetComponent<ThisAction>();

        if (actionScript != null)
        {
            CmdPlayCard(card, index);
        }
    }
    void StartTargetingMode(GameObject card, MagicTargetType type)
    {
        isTargeting = true;
        activeMagicCard = card;
        currentTargetCriteria = type;

        // Playing the card from hand is already the deliberate "yes, use this
        // effect" (unlike Shadow Imp/Aetherwing, which piggyback on summoning
        // a monster and never got their own confirmation click), so this only
        // needs the same highlight-valid-targets treatment, not a confirm box.
        foreach (LabyrinthObject candidate in FindObjectsOfType<LabyrinthObject>())
        {
            if (!CheckTargetValidity(card, candidate, type)) continue;
            LabyrinthTile tile = candidate.GetComponentInParent<LabyrinthTile>();
            if (tile != null) tile.GlowBlock();
        }

        string hint = type == MagicTargetType.UnmovedAlly ? "choose one of your lit monsters that hasn't moved this turn"
            : type == MagicTargetType.AnyAlly ? "choose one of your lit monsters"
            : type == MagicTargetType.AnyUnit ? "choose any lit monster"
            : "choose a lit enemy monster";
        Debug.Log(card.GetComponent<ThisMagic>().magicName + ": " + hint + " (right-click to cancel).");
    }

    bool CheckTargetValidity(GameObject magicCard, LabyrinthObject monster, MagicTargetType type)
    {
        bool isEnemy = !monster.hasAuthority;
        bool isAttack = monster.attackMode;
        bool isValidTargetType = false;

        switch (type)
        {
            case MagicTargetType.EnemyAttack: isValidTargetType = isEnemy && isAttack; break;
            case MagicTargetType.EnemyDefense: isValidTargetType = isEnemy && !isAttack; break;
            case MagicTargetType.AnyEnemy: isValidTargetType = isEnemy; break;
            case MagicTargetType.AnyAlly: isValidTargetType = !isEnemy; break;
            case MagicTargetType.AnyUnit: isValidTargetType = true; break;
            case MagicTargetType.UnmovedAlly: isValidTargetType = !isEnemy && !monster.hasMovedThisTurn; break;
            default: isValidTargetType = false; break;
        }

        ThisMagic magicScript = magicCard != null ? magicCard.GetComponent<ThisMagic>() : null;
        if (isValidTargetType && magicScript != null && ThisMagic.TryGetRequiredEquipType(magicScript.id, out Type requiredType))
        {
            ThisCard targetCard = monster.card != null ? monster.card.GetComponent<ThisCard>() : null;
            isValidTargetType = targetCard != null && targetCard.currentTypes.Contains(requiredType);
        }

        return isValidTargetType;
    }

    // Shared validity check for the monster-ability targeting flow (Shadow
    // Imp, Rattlesnake, Frost Wraith, Shy Magician, Spirit tributes). Used
    // both to decide what to highlight the moment targeting starts and to
    // validate the actual click, so the two can never drift apart.
    bool IsValidMonsterEffectTarget(string effect, GameObject effectCard, LabyrinthObject candidate)
    {
        if (candidate == null) return false;

        switch (effect)
        {
            case "ShadowImp":
                {
                    ThisCard targetCard = candidate.card != null ? candidate.card.GetComponent<ThisCard>() : null;
                    return targetCard != null && targetCard.currentAttributes.Contains(Attribute.Dark);
                }
            case "Rattlesnake":
                // "you target one monster on the field" -- no ownership restriction.
                return true;
            case "FrostWraith":
                return IsTileInAnyCardBase(candidate);
            case "ShyMagician":
                {
                    ThisCard targetCard = candidate.card != null ? candidate.card.GetComponent<ThisCard>() : null;
                    return candidate.hasAuthority && targetCard != null && targetCard.currentTypes.Contains(Type.Mage);
                }
            case "SpiritTribute":
                {
                    ThisCard spiritCard = effectCard.GetComponent<ThisCard>();
                    ThisCard targetCard = candidate.card != null ? candidate.card.GetComponent<ThisCard>() : null;
                    bool isLabyrinthSpirit = spiritCard.id == 35;
                    bool attributeMatches = isLabyrinthSpirit
                        || (targetCard != null && spiritCard.currentAttributes.Count > 0 && targetCard.currentAttributes.Contains(spiritCard.currentAttributes[0]));
                    bool isNotSelf = candidate.card != effectCard;
                    return candidate.hasAuthority && targetCard != null && isNotSelf && attributeMatches;
                }
        }
        return false;
    }

    bool HasAnyValidMonsterEffectTarget(string effect, GameObject effectCard)
    {
        foreach (LabyrinthObject candidate in FindObjectsOfType<LabyrinthObject>())
            if (IsValidMonsterEffectTarget(effect, effectCard, candidate)) return true;
        return false;
    }

    // Glows the tile under every currently-valid target green, mirroring the
    // existing movement/attack highlight convention (GlowBlock/RedGlowBlock),
    // so the player sees their legal options up front instead of finding out
    // only after an "Invalid Target" log message.
    void HighlightValidMonsterTargets(string effect, GameObject effectCard)
    {
        foreach (LabyrinthObject candidate in FindObjectsOfType<LabyrinthObject>())
        {
            if (!IsValidMonsterEffectTarget(effect, effectCard, candidate)) continue;
            LabyrinthTile tile = candidate.GetComponentInParent<LabyrinthTile>();
            if (tile != null) tile.GlowBlock();
        }
    }

    public void CancelTargeting()
    {
        isTargeting = false;

        if (activeMagicCard != null)
        {
            CmdPlayerDestroyCard(activeMagicCard, 0);
        }

        // StopGlowBlock (not GridBehavior.ResetTileColors -- that only clears
        // the Quad child, leaving the tile's own renderer stuck green and
        // isHighlighted stuck true, which then skews future hover colors)
        // clears everything GlowBlock touched, and only on tiles this
        // targeting session actually highlighted.
        foreach (LabyrinthTile tile in FindObjectsOfType<LabyrinthTile>())
            if (tile.isHighlighted) tile.StopGlowBlock();

        activeMagicCard = null;
        activeMonsterEffectCard = null;
        pendingMonsterEffect = "";
        pendingSwapFirst = null;
        Debug.Log("Targeting Cancelled. Spell fizzled and went to Graveyard.");
    }

    // Frost Wraith: "You can tribute this card to target one monster in the
    // Card Base and it gains 'Immobile' property." Entry point called from
    // ItemController's right-click context menu on a summoned Frost Wraith.
    public void StartFrostWraithTribute(GameObject frostWraithCard)
    {
        isTargeting = true;
        activeMonsterEffectCard = frostWraithCard;
        pendingMonsterEffect = "FrostWraith";
        HighlightValidMonsterTargets("FrostWraith", frostWraithCard);
        Debug.Log("Frost Wraith: Select a monster in a Card Base to make Immobile!");
    }

    // Matches the summon/tribute-zone rule elsewhere (GridBehavior.cs,
    // ThisCard.IsInsideOwnCardBase()): a Card Base tile is row 0 or row 15,
    // columns 2-8. Frost Wraith's target can be in either player's Card Base.
    bool IsTileInAnyCardBase(LabyrinthObject target)
    {
        if (target == null) return false;
        GridStat tile = target.GetComponentInParent<GridStat>();
        if (tile == null) return false;
        return (tile.y == 0 || tile.y == 15) && tile.x >= 2 && tile.x <= 8;
    }

    [Command]
    public void CmdTributeFrostWraith(GameObject frostWraithCard, GameObject targetMonsterObj)
    {
        ServerTributeFrostWraith(frostWraithCard, targetMonsterObj);
    }

    // Server-side versions of the monster abilities (the commands above and
    // below, and the CPU player). Same rule checks either way.
    public void ServerTributeFrostWraith(GameObject frostWraithCard, GameObject targetMonsterObj)
    {
        if (!NetworkServer.active || frostWraithCard == null) return;
        LabyrinthObject targetMonster = targetMonsterObj != null ? targetMonsterObj.GetComponent<LabyrinthObject>() : null;
        if (targetMonster == null) return;
        string why = ServerTurnProblem();
        if (why == null && (!OwnedByCaller(frostWraithCard) || !CardOnField(frostWraithCard) || frostWraithCard.GetComponent<ThisCard>().id != 47)) why = "not this player's Frost Wraith on the field";
        if (ServerReject("Frost Wraith tribute", why)) return;

        targetMonster.isImmobile = true;
        ThisCard targetCardScript = targetMonster.card != null ? targetMonster.card.GetComponent<ThisCard>() : null;
        if (targetCardScript != null) targetCardScript.isImmobile = true;
        if (targetMonster.card != null) RpcShowCard(targetMonster.card, "SetImmobile", 0);

        Debug.Log("Frost Wraith tributed! " + (targetCardScript != null ? targetCardScript.cardName : targetMonsterObj.name) + " is now Immobile.");

        LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();
        foreach (LabyrinthObject lo in allMonsters)
        {
            if (lo.card == frostWraithCard)
            {
                lo.ServerDestroyWithVanish();
                break;
            }
        }

        RpcShowCard(frostWraithCard, "PlayerDestroyed", 0);
    }

    // Water/Fire/Nature/Wind/Labyrinth Spirit: "You can tribute this card to
    // grant another [attribute] monster you control this card's
    // properties." All five share this one implementation -- the elemental
    // four restrict the target to their own attribute (read dynamically off
    // the spirit's own card data), Labyrinth Spirit (id 35) allows any
    // monster. Entry point called from ItemController's right-click context
    // menu on a summoned Spirit.
    public void StartSpiritTribute(GameObject spiritCard)
    {
        isTargeting = true;
        activeMonsterEffectCard = spiritCard;
        pendingMonsterEffect = "SpiritTribute";
        HighlightValidMonsterTargets("SpiritTribute", spiritCard);
        Debug.Log("Select one of your monsters to grant Wallwalk!");
    }

    [Command]
    public void CmdGrantWallwalk(GameObject spiritCard, GameObject targetMonsterObj)
    {
        ServerGrantWallwalk(spiritCard, targetMonsterObj);
    }

    public void ServerGrantWallwalk(GameObject spiritCard, GameObject targetMonsterObj)
    {
        if (!NetworkServer.active) return;
        ThisCard spirit = spiritCard != null ? spiritCard.GetComponent<ThisCard>() : null;
        LabyrinthObject targetMonster = targetMonsterObj != null ? targetMonsterObj.GetComponent<LabyrinthObject>() : null;
        if (spirit == null || targetMonster == null || targetMonster.card == spiritCard) return;
        string why = ServerTurnProblem();
        if (why == null && (!OwnedByCaller(spiritCard) || !CardOnField(spiritCard))) why = "not this player's Spirit on the field";
        if (why == null && !OwnedByCaller(targetMonsterObj)) why = "Wallwalk can only go to your own monster";
        if (ServerReject("Spirit tribute", why)) return;

        ThisCard targetCardScript = targetMonster.card != null ? targetMonster.card.GetComponent<ThisCard>() : null;
        if (targetCardScript != null) targetCardScript.grantedWallwalk = true;
        if (targetMonster.card != null) RpcShowCard(targetMonster.card, "GrantWallwalk", 0);

        Debug.Log(spirit.cardName + " tributed! " + (targetCardScript != null ? targetCardScript.cardName : targetMonsterObj.name) + " gained Wallwalk.");

        LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();
        foreach (LabyrinthObject lo in allMonsters)
        {
            if (lo.card == spiritCard)
            {
                lo.ServerDestroyWithVanish();
                break;
            }
        }

        RpcShowCard(spiritCard, "PlayerDestroyed", 0);
    }

    // Shy Magician: "Once per duel, you can select two of your Mage-type
    // monsters and those monsters exchange positions on the labyrinth."
    // Entry point called from ItemController's right-click context menu on
    // a summoned, not-yet-used Shy Magician.
    public void StartShyMagicianSwap(GameObject shyMagicianCard)
    {
        isTargeting = true;
        activeMonsterEffectCard = shyMagicianCard;
        pendingMonsterEffect = "ShyMagician";
        pendingSwapFirst = null;
        HighlightValidMonsterTargets("ShyMagician", shyMagicianCard);
        Debug.Log("Shy Magician: Select the first Mage-type monster to swap!");
    }

    [Command]
    public void CmdSwapMonsterPositions(GameObject shyMagicianCard, GameObject monsterAObj, GameObject monsterBObj)
    {
        ServerSwapMonsterPositions(shyMagicianCard, monsterAObj, monsterBObj);
    }

    public void ServerSwapMonsterPositions(GameObject shyMagicianCard, GameObject monsterAObj, GameObject monsterBObj)
    {
        if (!NetworkServer.active) return;
        ThisCard shyCard = shyMagicianCard != null ? shyMagicianCard.GetComponent<ThisCard>() : null;
        if (shyCard == null || shyCard.abilityUsed) return;

        LabyrinthObject a = monsterAObj != null ? monsterAObj.GetComponent<LabyrinthObject>() : null;
        LabyrinthObject b = monsterBObj != null ? monsterBObj.GetComponent<LabyrinthObject>() : null;
        if (a == null || b == null || a == b) return;
        string why = ServerTurnProblem();
        if (why == null && (!OwnedByCaller(shyMagicianCard) || !CardOnField(shyMagicianCard))) why = "not this player's Shy Magician on the field";
        if (why == null && (!OwnedByCaller(monsterAObj) || !OwnedByCaller(monsterBObj))) why = "both monsters must be your own";
        if (ServerReject("Shy Magician swap", why)) return;

        // currentTileName is a SyncVar with a hook (OnTileNameChanged) that
        // reparents/snaps the monster to its new tile on every client, so
        // swapping the strings alone is enough -- no manual reparenting here.
        string tileA = a.currentTileName;
        string tileB = b.currentTileName;
        a.currentTileName = tileB;
        b.currentTileName = tileA;

        shyCard.abilityUsed = true;
        RpcShowCard(shyMagicianCard, "MarkAbilityUsed", 0);

        Debug.Log("Shy Magician: swapped positions of "
            + (a.card != null ? a.card.GetComponent<ThisCard>().cardName : a.name) + " and "
            + (b.card != null ? b.card.GetComponent<ThisCard>().cardName : b.name) + ".");
    }

    // Spooky Man: "When this card is destroyed by battle you can revive one
    // Undead-type monster with less squares than this card from your
    // Graveyard to the same square as this card." Called by
    // LabyrinthObject.CheckSpookyManRevival on the dead monster's OWN
    // PlayerManager, right before it's destroyed.
    // Not [Server]-attributed: Mirror's weaver produces invalid IL for this
    // method signature on this Unity/Mirror combo (same issue hit earlier
    // with OnStartServer/ServerSpawnTreasure after the 2022.3 upgrade), so
    // this guards manually instead.
    public void ServerOfferSpookyManRevival(string deathTileName, int spookyStars)
    {
        if (!Mirror.NetworkServer.active) return;

        bool anyEligible = false;
        foreach (ThisCard c in FindObjectsOfType<ThisCard>())
        {
            if (c.connectionToClient != connectionToClient) continue;
            if (!c.beInGraveyard) continue;
            if (!c.currentTypes.Contains(Type.Undead)) continue;
            if (c.stars >= spookyStars) continue;
            anyEligible = true;
            break;
        }
        if (!anyEligible) return; // nothing to choose from -- no prompt

        CpuPlayer cpu = GetComponent<CpuPlayer>();
        if (cpu != null) { cpu.ReviveWithSpookyMan(deathTileName, spookyStars); return; } // no screen to ask on

        TargetChooseSpookyManRevival(connectionToClient, deathTileName, spookyStars);
    }

    // Tells the owning client which death square and star ceiling to offer,
    // then opens their own Graveyard inspector so they can pick exactly
    // which eligible Undead monster to revive (see PopulateGraveyardColumn).
    [TargetRpc]
    void TargetChooseSpookyManRevival(NetworkConnection target, string deathTileName, int spookyStars)
    {
        pendingRevivalTile = deathTileName;
        pendingRevivalMinStars = spookyStars;
        OpenGraveyardInspector();
    }

    [Command]
    public void CmdResolveSpookyManRevival(GameObject reviveCard, string tileName, int freeIndex)
    {
        ServerResolveSpookyManRevival(reviveCard, tileName, freeIndex);
    }

    public void ServerResolveSpookyManRevival(GameObject reviveCard, string tileName, int freeIndex)
    {
        if (!NetworkServer.active) return;
        if (reviveCard == null || !OwnedByCaller(reviveCard)) return;
        ThisCard cardScript = reviveCard != null ? reviveCard.GetComponent<ThisCard>() : null;
        if (cardScript == null || !cardScript.beInGraveyard) return; // already resolved or invalid

        GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
        Transform tile = gridGen != null ? gridGen.transform.Find(tileName) : null;
        if (tile != null && tile.GetComponentInChildren<LabyrinthObject>() != null)
        {
            Debug.Log("Spooky Man revival failed: the square is no longer empty.");
            return;
        }

        // The free slot is chosen on the owner's machine: each player's slots
        // only exist on their own screen, so the server can't look them up.
        if (freeIndex < 0)
        {
            Debug.Log("Spooky Man revival failed: no free monster slot.");
            return;
        }

        cardScript.beInGraveyard = false;
        cardScript.summoned = true;
        cardScript.attackmode = true;

        // Reuses the same cross-client reparent-into-socket logic a normal
        // summon uses, so the revived card appears correctly on both
        // players' screens.
        RpcShowCard(reviveCard, "Played", freeIndex);

        ServerSpawnMonster(cardScript.thisId, tileName, reviveCard.GetComponent<NetworkIdentity>());

        Debug.Log("Spooky Man revived " + cardScript.cardName + "!");
    }

    static bool IsInActionZone(Transform card)
    {
        return card.parent != null && card.parent.name.Contains("ActionSlot");
    }

    bool HasValidAetherwingTarget()
    {
        if (EnemyActionSockets == null) return false;

        foreach (GameObject slot in EnemyActionSockets)
        {
            if (slot == null) continue;

            // Any card in the opponent's Magic/Action zones counts, including
            // face-down Action cards (which are never "activated" until sprung).
            foreach (Transform child in slot.transform)
                if (child.GetComponent<ThisMagic>() != null || child.GetComponent<ThisAction>() != null) return true;
        }

        return false;
    }

    [Command]
    public void CmdPlayCard(GameObject card, int index)
    {
        ServerPlayCard(card, index);
    }

    public void ServerPlayCard(GameObject card, int index)
    {
        if (!NetworkServer.active) return;
        if (card == null || !OwnedByCaller(card)) return;
        if (card.GetComponent<ThisCard>() != null)
        {
            // Shown only once the host has actually summoned it (the summon
            // command arrives first; a refused summon never reaches here).
            if (!CardOnField(card)) { Debug.Log("[SERVER] Monster card not shown: its summon was refused."); return; }
        }
        else if (ServerReject("Card play", ServerTurnProblem()))
        {
            if (!IsCpu) TargetReturnToHand(connectionToClient, card);
            return;
        }
        ThisMagic spell = card.GetComponent<ThisMagic>();
        if (spell != null)
        {
            Magic data = MagicData(spell.thisId);
            if (data != null && data.drawXcards > 0) serverSpellDraws += data.drawXcards;
        }
        RpcShowCard(card, "Played",index);
        if (spell != null) ServerAnnounce(card);
    }

    // An equip card has gone to the Graveyard: undo exactly what it did to the
    // monster it was equipped to (if that monster is still on the field), on
    // the server and, through the same messages used to apply it, on both
    // screens. Runs on the host (see the "Destroyed" handlers in RpcShowCard).
    public void ServerUnequip(GameObject magicCard)
    {
        ThisMagic magic = magicCard != null ? magicCard.GetComponent<ThisMagic>() : null;
        if (!NetworkServer.active || magic == null || magic.equippedTo == null) return;

        GameObject monsterCard = magic.equippedTo;
        magic.equippedTo = null;
        ThisCard tc = monsterCard.GetComponent<ThisCard>();
        if (tc == null) return;
        if (tc.equippedTo == magicCard) tc.equippedTo = null;
        if (tc.beInGraveyard) return; // the monster itself is gone: nothing to undo

        LabyrinthObject monster = null;
        foreach (LabyrinthObject m in FindObjectsOfType<LabyrinthObject>())
            if (m.card == monsterCard) { monster = m; break; }

        if (magic.equipBoost != 0) // Divine Sword, Blastigator, typed armour
        {
            tc.boost -= magic.equipBoost;
            RpcShowCard(monsterCard, "EquipBoost", -magic.equipBoost);
            if (ThisMagic.TryGetRequiredEquipType(magic.id, out Type _))
            {
                tc.defBoost -= magic.equipBoost;
                RpcShowCard(monsterCard, "EquipDefBoost", -magic.equipBoost);
            }
        }
        if (magic.appliedStarChange != 0) // Fleetfoot Blessing, Weighted Shackles
        {
            int undo = -magic.appliedStarChange;
            if (monster != null) monster.moveRange = Mathf.Max(1, monster.moveRange + undo);
            tc.stars = Mathf.Max(1, tc.stars + undo);
            RpcShowCard(monsterCard, "ChangeStars", undo);
            magic.appliedStarChange = 0;
        }
        if (magic.removedImmobile) // Mechanical Legs had freed an Immobile monster
        {
            if (monster != null) monster.isImmobile = true;
            tc.isImmobile = true;
            RpcShowCard(monsterCard, "SetImmobile", 0);
            magic.removedImmobile = false;
        }
        tc.RecalculateStats();
        Debug.Log("[SERVER] " + magic.magicName + " left the field: its effect on " + tc.cardName + " was undone.");
    }

    public static Magic MagicData(int id) => MagicDataBase.GetMagic(id);

    // A spell without a target has done its job: it goes to the Graveyard
    // and can't be used again. (A player's own screen does this for their
    // spells; the CPU has no screen.)
    public void ServerFinishSpell(GameObject card)
    {
        if (!NetworkServer.active || card == null) return;
        serverResolvedMagic.Add(card.GetComponent<NetworkIdentity>().netId);
        RpcShowCard(card, "PlayerDestroyed", 0);
    }

    [Command]
    public void CmdOpponentDestroyCard(GameObject card, int index)
    {
        ServerOpponentDestroyCard(card, index);
    }

    public void ServerOpponentDestroyCard(GameObject card, int index)
    {
        if (!NetworkServer.active) return;
        // Aetherwing Butterfly: destroys one of the OPPONENT's cards on the field.
        if (card == null || OwnedByCaller(card) || !IsInActionZone(card.transform)) return;
        if (ServerReject("Destroy", ServerTurnProblem())) return;
        RpcShowCard(card, "OpponentDestroyed", index);
    }

    [Command]
    public void CmdPlayerDestroyCard(GameObject card, int index)
    {
        ServerDestroyOwnCard(card, index);
    }

    public void ServerDestroyOwnCard(GameObject card, int index)
    {
        if (!NetworkServer.active) return;
        if (card == null || !OwnedByCaller(card)) return;
        // Sending your own monster on the field to the Graveyard is a
        // tribute: it pays for one 5+ star summon this turn. It leaves the
        // field record at once, so the summon it pays for (which can arrive
        // before the old monster has finished leaving the board) still finds
        // its zone free.
        if (CardOnField(card))
        {
            serverTributeCredit++;
            serverCardsOnField.Remove(card.GetComponent<NetworkIdentity>().netId);
        }
        RpcShowCard(card, "PlayerDestroyed", index);
    }

    [Command]
    public void CmdChangeAttack(GameObject card,int index)
    {
        RpcShowCard(card, "ChangeAttack", index);
    }

    [Command]
    public void CmdChangeDefense(GameObject card, int index)
    {
        RpcShowCard(card, "ChangeDefense", index);
    }

    [Command]
    public void CmdEquipBoost(GameObject card,int equipBoost)
    {
        RpcShowCard(card, "EquipBoost", equipBoost);
    }

    [ClientRpc]
    public void RpcShowCard(GameObject card, string type, int index)
    {
        if (card == null) return;

        if (type == "Dealt")
        {
            if (hasAuthority)
            {
                GameObject handAnchor = GameObject.Find("Hand_Anchor");
                if (handAnchor != null)
                {
                    card.transform.SetParent(handAnchor.transform);
                    card.transform.localScale = new Vector3(0.001f, 0.001f, 0.001f);
                    card.transform.localPosition = new Vector3(index * 0.1f, 0, 0);
                    card.transform.localRotation = Quaternion.identity;

                    if (card.GetComponent<ThisCard>() != null)
                        card.GetComponent<ThisCard>().cardBack = false;

                    if (card.GetComponent<ThisMagic>() != null)
                        card.GetComponent<ThisMagic>().cardBack = false;

                    if (card.GetComponent<ThisAction>() != null)
                    {
                        card.GetComponent<ThisAction>().cardBack = false;
                        CanvasGroup cg = card.GetComponent<CanvasGroup>();
                        if (cg != null) cg.alpha = 1.0f;
                    }
                }
            }
            else
            {
                if (EnemyArea != null)
                {
                    card.transform.SetParent(EnemyArea.transform);
                    card.transform.localPosition = new Vector3(index * 0.1f, 0, 0);
                    card.transform.localScale = new Vector3(0.001f, 0.001f, 0.001f); // same size as your own hand

                    if (card.GetComponent<ThisCard>() != null)
                        card.GetComponent<ThisCard>().cardBack = true;

                    if (card.GetComponent<ThisMagic>() != null)
                        card.GetComponent<ThisMagic>().cardBack = true;

                    if (card.GetComponent<ThisAction>() != null)
                        card.GetComponent<ThisAction>().cardBack = true;
                }
            }
        }
        else if (type == "Played")
        {
            MatchStats.CardPlayed(card, hasAuthority);
            if (card.GetComponent<ThisMagic>() != null) SoundFX.Play("spell");
            else if (card.GetComponent<ThisAction>() != null) SoundFX.Play("card_set", 0.7f);
            Transform targetSocket = null;

            if (hasAuthority)
            {
                if (card.GetComponent<ThisMagic>() != null) targetSocket = PickSocket(PlayerActionSockets, index, card);
                if (card.GetComponent<ThisCard>() != null) targetSocket = PickSocket(PlayerSockets, index, card);
                if (card.GetComponent<ThisAction>() != null) targetSocket = PickSocket(PlayerActionSockets, index, card);

                CmdGMCardPlayed();
            }
            else
            {
                if (card.GetComponent<ThisMagic>() != null) targetSocket = PickSocket(EnemyActionSockets, index, card);
                if (card.GetComponent<ThisCard>() != null) targetSocket = PickSocket(EnemySockets, index, card);
                if (card.GetComponent<ThisAction>() != null) targetSocket = PickSocket(EnemyActionSockets, index, card);
            }

            if (targetSocket != null)
            {
                card.transform.SetParent(targetSocket, true);

                // A card coming back from the graveyard (e.g. Spooky Man's
                // revival) had its colliders switched off there; without them
                // it can't be hovered or right-clicked on the field.
                foreach (Collider cardCollider in card.GetComponentsInChildren<Collider>(true))
                    cardCollider.enabled = true;

                card.transform.localPosition = new Vector3(0, 1.0f, 0);
                card.transform.localScale = new Vector3(0.01f, 0.0075f, 0.01f);

                if (hasAuthority)
                {
                    card.transform.localRotation = Quaternion.Euler(90, 0, 0);
                }
                else
                {
                    card.transform.localRotation = Quaternion.Euler(90, 0, 180);
                }

                if (card.GetComponent<ThisMagic>() != null)
                {
                    card.GetComponent<ThisMagic>().cardBack = false;
                    card.GetComponent<ThisMagic>().activated = true;
                    card.GetComponent<ThisMagic>().faceup = true;
                }
                if (card.GetComponent<ThisCard>() != null)
                {
                    card.GetComponent<ThisCard>().cardBack = false;
                    card.GetComponent<ThisCard>().summoned = true;
                    card.GetComponent<ThisCard>().faceup = true;
                }
                if (card.GetComponent<ThisAction>() != null)
                {
                    ThisAction ta = card.GetComponent<ThisAction>();
                    ta.activated = false;
                    ta.faceup = false;

                    CanvasGroup cg = card.GetComponent<CanvasGroup>();

                    if (hasAuthority)
                    {
                        ta.cardBack = false;
                        if (cg != null) cg.alpha = 0.5f;
                    }
                    else
                    {
                        ta.cardBack = true;
                        if (cg != null) cg.alpha = 1.0f;
                    }
                }
            }
        }
        else if (type == "OpponentDestroyed")
        {
            MatchStats.CardToGraveyard(card, !hasAuthority);
            if (card.GetComponent<ThisCard>() != null)
            {
                card.GetComponent<ThisCard>().beInGraveyard = true;
                MonstersPlayed--;
            }
            if (card.GetComponent<ThisAction>() != null) card.GetComponent<ThisAction>().beInGraveyard = true;
            if (card.GetComponent<ThisMagic>() != null)
            {
                card.GetComponent<ThisMagic>().beInGraveyard = true;
                if (isServer) ServerUnequip(card); // an equip leaving the field takes its effect with it
            }

            GameObject targetYard = hasAuthority ? EnemyYard : PlayerYard;

            SendCardToGraveyardPile(card, targetYard);
        }
        else if (type == "PlayerDestroyed")
        {
            MatchStats.CardToGraveyard(card, hasAuthority);
            if (card.GetComponent<ThisCard>() != null)
                card.GetComponent<ThisCard>().beInGraveyard = true;
            if (card.GetComponent<ThisAction>() != null) card.GetComponent<ThisAction>().beInGraveyard = true;
            if (card.GetComponent<ThisMagic>() != null)
            {
                card.GetComponent<ThisMagic>().beInGraveyard = true;
                if (isServer) ServerUnequip(card); // an equip leaving the field takes its effect with it
            }

            GameObject targetYard = hasAuthority ? PlayerYard : EnemyYard;

            SendCardToGraveyardPile(card, targetYard);
        }
        else if (type == "ChangeAttack")
        {
            float zRot = hasAuthority ? 90 : -90;
            if (!hasAuthority) zRot = -zRot;

            card.transform.Rotate(0, 0, zRot);
            card.GetComponent<ThisCard>().attackmode = true;
        }
        else if (type == "ChangeDefense")
        {
            float zRot = hasAuthority ? -90 : 90;
            if (!hasAuthority) zRot = -zRot;

            card.transform.Rotate(0, 0, zRot);
            card.GetComponent<ThisCard>().attackmode = false;
        }
        else if (type == "EquipBoost")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                if (!isServer)
                {
                    tc.boost += index;
                }
            }
        }
        else if (type == "EquipDefBoost")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null && !isServer) tc.defBoost += index;
        }
        else if (type == "ChangeStars")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                if (!isServer)
                {
                    tc.stars = Mathf.Max(1, tc.stars + index); // never below 1 square
                }
            }
        }
        else if (type == "RemoveImmobile")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.isImmobile = false;
            }
        }
        else if (type == "SetImmobile")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.isImmobile = true;
            }
        }
        else if (type == "MarkAbilityUsed")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.abilityUsed = true;
            }
        }
        else if (type == "GrantWallwalk")
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.grantedWallwalk = true;
            }
        }

        if (hasAuthority)
        {
            CalculateBoardAuras();
        }
    }
    [Command]
    public void CmdGMChangeState(string stateRequest)
    {
        RpcGMChangeState(stateRequest);
    }

    [ClientRpc]
    void RpcGMChangeState(string stateRequest)
    {
        if (stateRequest == "Action Phase" && hasAuthority == true)
        {
            UIManager.updateButtonText("Action Phase");
            UIManager.updateTurnText();
        }
        else if (stateRequest == "Draw Cards")
        {
            UIManager.updateButtonText("Draw Cards");
            UIManager.updateTurnText();
        }
    }

    [Command]
    void CmdGMCardPlayed()
    {
        RpcGMCardPlayed();
    }

    [ClientRpc]
    void RpcGMCardPlayed()
    {
        GameManager.CardPlayed();
    }

    [Command]
    public void CmdGMChangeLP(int playerLP,int opponentLP)
    {
        ServerChangeLP(playerLP, opponentLP);
    }

    // Same convention as GameManager.ChangeLP: positive values are LP lost,
    // first for the caster, second for their opponent.
    public void ServerChangeLP(int playerLP, int opponentLP)
    {
        if (!NetworkServer.active) return;
        if (ServerReject("Life point change", ServerTurnProblem())) return;
        RpcGMChangeLP(playerLP, opponentLP);
    }

    [ClientRpc]
    public void RpcGMChangeLP(int playerLP, int opponentLP)
    {
        GameManager.ChangeLP(playerLP, opponentLP, hasAuthority);
    }

    // Whose turn it is, tracked once on the server. Each machine is told the
    // result (RpcGMChangeTurn) instead of flipping its own flag, so the two
    // screens can't drift apart (e.g. after a double-clicked End Turn).
    static bool serverHostHasTurn;
    static int serverTurnNumber;
    public static bool ServerHostHasTurn => serverHostHasTurn;

    [Command]
    public void CmdChangeTurn()
    {
        ServerEndTurn();
    }

    public void ServerEndTurn()
    {
        if (!NetworkServer.active) return;
        if (GameManager.IsGameOver) return;
        if (LabyrinthObject.AnyAttackAwaitingTrap()) { Debug.Log("[SERVER] End Turn ignored: an attack is waiting on a trap answer."); return; }
        bool callerIsHost = connectionToClient == NetworkServer.localConnection;
        if (callerIsHost != serverHostHasTurn)
        {
            Debug.Log("[SERVER] End Turn ignored: it is not this player's turn.");
            return;
        }
        serverHostHasTurn = !serverHostHasTurn;
        serverTurnNumber++;

        serverPickupSummons.Clear();
        PlayerManager[] allPlayers = FindObjectsOfType<PlayerManager>();
        foreach (PlayerManager player in allPlayers)
        {
            player.hasDrawnThisTurn = false;
            player.serverSummonsThisTurn = 0;
            player.serverTributeCredit = 0;
            player.serverDrewThisTurn = false;
            player.serverSpellDraws = 0;

            player.honeySnareActive = false; 

            if (player.sprintBoostActive && player.sprintBoostTarget != null)
            {
                LabyrinthObject lo = player.sprintBoostTarget.GetComponent<LabyrinthObject>();
                if (lo != null) lo.moveRange -= 4;
            }
            player.serverSprintMonster = null; // Sprint Boost's lock ends with the turn
        }

        GridStat[] allTiles = FindObjectsOfType<GridStat>();
        foreach (GridStat tile in allTiles)
        {
            if (tile.isFatalSquare)
            {
                tile.trapDuration--;
                if (tile.trapDuration <= 0)
                {
                    tile.isFatalSquare = false;
                    RpcResetTileColor(tile.gameObject.name);
                }
            }
        }

        if (treasureRespawnCountdown > 0)
        {
            treasureRespawnCountdown--;
            if (treasureRespawnCountdown == 0) ServerSpawnTreasure();
            RpcTreasureCountdown(treasureRespawnCountdown);
        }

        GridBehavior floodGrid = FindGridBehavior();
        if (floodGrid != null && floodGrid.floodTurnsLeft > 0)
        {
            floodGrid.floodTurnsLeft--;
            if (floodGrid.floodTurnsLeft == 0) RpcClearFlood();
        }

        serverPositionChanged.Clear();
        RpcGMChangeTurn(serverHostHasTurn, serverTurnNumber);

        serverStartTrapPrompts.Clear();
        ThisAction[] allActions = FindObjectsOfType<ThisAction>();
        foreach (ThisAction action in allActions)
        {
            if (action.id == 3 && action.IsSetOnField)
            {
                {
                    NetworkIdentity trapIdentity = action.GetComponent<NetworkIdentity>();
                    PlayerManager ownerPM = trapIdentity.connectionToClient.identity.GetComponent<PlayerManager>();

                    CpuPlayer cpu = ownerPM != null ? ownerPM.GetComponent<CpuPlayer>() : null;
                    if (cpu != null)
                    {
                        // The CPU decides for itself, and only at the start of
                        // its opponent's turn (it would only freeze itself on its own).
                        if (serverHostHasTurn && cpu.WantsHoneySnare())
                        {
                            Debug.Log("[CPU] Activates Honey Snare.");
                            ownerPM.ServerAnswerTrapPrompt(true, action.gameObject, null, null);
                        }
                    }
                    else if (ownerPM != null)
                    {
                        // Hold the game until they answer; the other player
                        // sees the "deciding whether to activate a trap" box.
                        serverStartTrapPrompts.Add(trapIdentity.netId);
                        foreach (PlayerManager other in FindObjectsOfType<PlayerManager>())
                            if (other != ownerPM && !other.IsCpu) other.TargetShowWaitingForTrap(other.connectionToClient, true);
                        ownerPM.TargetAskActivateTrap(trapIdentity.connectionToClient, action.gameObject, null, null);
                    }
                }
            }
        }
    }

    [ClientRpc]
    public void RpcResetTileColor(string tileName)
    {
        GameObject tileObj = GameObject.Find(tileName);
        LabyrinthTile lt = tileObj != null ? tileObj.GetComponent<LabyrinthTile>() : null;
        if (lt != null) lt.SetFatalMark(false);
    }

    [ClientRpc]
    public void RpcGMChangeTurn(bool hostHasTurn, int turnNumber)
    {
        ThisCard[] allCardsOnBoard = FindObjectsOfType<ThisCard>();
        foreach (ThisCard c in allCardsOnBoard)
        {
            c.tempAtk = 0;
            c.tempDef = 0;
        }
        PlayerManager pm = NetworkClient.connection.identity.GetComponent<PlayerManager>();
        pm.IsMyTurn = pm.isServer ? hostHasTurn : !hostHasTurn;
        TurnBanner.Show(pm.IsMyTurn);
        pm.hasDrawnThisTurn = false;

        sprintBoostActive = false;
        sprintBoostTarget = null;
        GameManager.turn = turnNumber;
        UIManager.updateTurnText();

        if (!hasAuthority)
        {
            UIManager.updateEndButtonColourMagenta();
            UIManager.updateButtonText("Enemy Turn");
        }
        if (hasAuthority)
        {
            UIManager.updateEndButtonColourBlue();

            if (!pm.hasDrawnInitialHand)
            {
                UIManager.updateButtonText("Draw Cards");
            }
            else
            {
                UIManager.updateButtonText("Draw Card");
            }
        }

        LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();
        foreach (LabyrinthObject monster in allMonsters)
        {
            monster.waitingToAttack = false; // local flag; a missed attack doesn't carry over
            if (isServer)
            {
                monster.hasMovedThisTurn = false;
                monster.hasAttackedThisTurn = false;
            }
        }

        nomoresummons = false;

        // Clear anything left half-done from the turn that just ended: a
        // selected monster's green squares, red attack targets, or a summon
        // that never got its square (that card goes back to the hand).
        if (pm.tempCard != null) pm.ReturnCardToHandLocal(pm.tempCard);
        GridBehavior selectionGrid = FindGridBehavior();
        if (selectionGrid != null) selectionGrid.ClearSelection();
    }

    [Command]
    public void CmdChangeBattlePosition(GameObject card, bool ATKDEF)
    {
        ServerChangeBattlePosition(card, ATKDEF);
    }

    public void ServerChangeBattlePosition(GameObject card, bool ATKDEF)
    {
        if (!NetworkServer.active || card == null) return;
        string why = ServerTurnProblem();
        if (why == null && (!OwnedByCaller(card) || !CardOnField(card))) why = "not this player's monster on the field";
        if (why == null && serverPositionChanged.Contains(card.GetComponent<NetworkIdentity>().netId)) why = "already changed position this turn";
        if (ServerReject("Battle position change", why)) return;
        serverPositionChanged.Add(card.GetComponent<NetworkIdentity>().netId);
        RpcGMChangeBattlePosition(card, ATKDEF);
    }

    [ClientRpc]
    public void RpcGMChangeBattlePosition(GameObject card, bool ATKDEF)
    {
        ThisCard tc = card.GetComponent<ThisCard>();
        if (tc != null)
        {
            tc.attackmode = ATKDEF;

            LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();
            foreach (LabyrinthObject m in allMonsters)
            {
                if (m.card == card)
                {
                    m.attackMode = ATKDEF;

                    if (ATKDEF && m.hasAuthority && IsMyTurn)
                    {
                        Debug.Log("Switched to Attack! Movement unlocked.");
                    }
                    break;
                }
            }
        }
    }

    // /// // // / // / / / /// // //////////////////////////////////////
    [Command]
    public void CmdZoomCard(string card)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].name == card)
            {
                //Input.mousePosition.x - Canvas.GetComponent<RectTransform>().rect.width / 2, Input.mousePosition.y
                zoomCard = Instantiate(cards[i], new Vector2(Input.mousePosition.x - Canvas.GetComponent<RectTransform>().rect.width / 2, Input.mousePosition.y - 200), Quaternion.identity);
                NetworkServer.Spawn(zoomCard);
                zoomCard.layer = LayerMask.NameToLayer("Zoom");
                TargetZoomCard(connectionToClient, zoomCard);
            }
        }
    }

    [TargetRpc]
    public void TargetZoomCard(NetworkConnection target, GameObject card)
    {
        if (hasAuthority)
        {
            RectTransform rect = card.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(240, 354);
            card.transform.SetParent(Canvas.transform, false);
        }
    }

    [Command]
    public void CmdDestroyZoomCard()
    {
        NetworkServer.Destroy(zoomCard);
    }
    // /// // // / // / / / /// // //////////////////////////////////////

    [Command]
    public void CmdSpawnMonster(int id, string tileName, NetworkIdentity cardNetId)
    {
        ServerTrySummon(cardNetId != null ? cardNetId.GetComponent<ThisCard>() : null, tileName);
    }

    // Server-side summon with all the rule checks; true if it happened.
    public bool ServerTrySummon(ThisCard card, string tileName)
    {
        if (!NetworkServer.active) return false;
        if (ServerReject("Summon", SummonProblem(card, tileName)))
        {
            if (card != null && OwnedByCaller(card.gameObject) && !IsCpu) TargetReturnToHand(connectionToClient, card.gameObject);
            return false;
        }
        if (!serverPickupSummons.Remove(card.netId)) // a treasure pickup is free
        {
            if (card.stars >= 5) serverTributeCredit--;
            serverSummonsThisTurn++;
        }
        ServerSpawnMonster(card.thisId, tileName, card.GetComponent<NetworkIdentity>()); // the card's own id
        return true;
    }

    const int MaxMonsterZones = 4;

    // This player's monster cards on the field, as the server records them.
    int ServerMonstersOnField()
    {
        int n = 0;
        foreach (ThisCard c in FindObjectsOfType<ThisCard>())
            if (OwnedByCaller(c.gameObject) && CardOnField(c.gameObject)) n++;
        return n;
    }

    string SummonProblem(ThisCard card, string tileName)
    {
        string turn = ServerTurnProblem();
        if (turn != null) return turn;
        if (card == null || !OwnedByCaller(card.gameObject)) return "not this player's monster card";
        if (card.beInGraveyard || serverCardsOnField.Contains(card.netId)) return "that card is already played";
        if (ServerMonstersOnField() >= MaxMonsterZones) return "all " + MaxMonsterZones + " monster zones are full";
        bool treasurePickup = serverPickupSummons.Contains(card.netId);
        if (!treasurePickup && serverSummonsThisTurn >= 1) return "already summoned this turn";
        if (!treasurePickup && card.stars >= 5 && serverTributeCredit <= 0) return "a 5+ star monster needs a tribute";

        GridBehavior gb = FindGridBehavior();
        Transform tile = gb != null ? gb.transform.Find(tileName) : null;
        GridStat stat = tile != null ? tile.GetComponent<GridStat>() : null;
        if (stat == null) return "unknown square";
        int ownBaseRow = connectionToClient == NetworkServer.localConnection ? 0 : gb.rows - 1;
        if (stat.y != ownBaseRow || stat.x < 2 || stat.x > 8) return "monsters are summoned into your own Card Base";
        if (tile.GetComponentInChildren<LabyrinthObject>() != null) return "that square is taken";
        return null;
    }

    // Server-side summon, so effects resolved inside another command (Spooky
    // Man's revival) can summon for the joining player too. Not
    // [Server]-attributed (see the weaver note on ServerResolveAttack).
    public void ServerSpawnMonster(int id, string tileName, NetworkIdentity cardNetId)
    {
        if (!NetworkServer.active) return;

        GameObject monster = Instantiate(LabyrinthObjectPrefab);
        LabyrinthObject script = monster.GetComponent<LabyrinthObject>();
        ThisCard cardScript = cardNetId.gameObject.GetComponent<ThisCard>();

        script.moveRange = cardScript.stars;
        script.monsterID = id;
        script.currentTileName = tileName;
        script.attackMode = cardScript.attackmode;
        script.turnSummoned = GameManager.turn;

        script.isImmobile = cardScript.isImmobile;

        // A card whose own base property is Immobile (e.g. Labyrinth Shield,
        // Frost Wraith) is bound the instant it's summoned, not just when some
        // other effect grants it the property.
        if (cardScript.cardProperty == Property.Immobile)
        {
            script.isImmobile = true;
            cardScript.isImmobile = true;
        }

        NetworkServer.Spawn(monster, connectionToClient);
        serverCardsOnField.Add(cardNetId.netId);
        RpcLinkMonsterToCard(monster, cardNetId.gameObject);

        if (script.isImmobile) RpcShowCard(cardNetId.gameObject, "SetImmobile", 0);

        if (cardScript.cardProperty == Property.Flood)
        {
            GridBehavior gb = FindGridBehavior();
            Transform tile = gb != null ? gb.transform.Find(tileName) : null;
            GridStat stat = tile != null ? tile.GetComponent<GridStat>() : null;
            if (stat != null) ServerFlood(gb, new[] { stat.x * gb.rows + stat.y }, FloodMonsterReach, FloodMonsterTurns);
        }
    }

    [ClientRpc]
    void RpcLinkMonsterToCard(GameObject monster, GameObject cardObj)
    {
        if (monster != null)
        {
            monster.GetComponent<LabyrinthObject>().card = cardObj;
        }
    }

    public void StartTributeProcess(GameObject card, GameObject slot, GameObject victim)
    {
        tempCard = card;
        tempSlot = slot;
        tempTributeVictim = victim;

        if (Canvas == null) Canvas = GameObject.Find("Canvas");

        string victimName = victim.GetComponent<ThisCard>().cardName;
        string newName = card.GetComponent<ThisCard>().cardName;

        SpawnTributeBox($"Tribute {victimName} to summon {newName}?", true);
    }

    public void StartSummonProcess(GameObject card, GameObject slot, bool needsTribute)
    {
        tempCard = card;
        tempSlot = slot;
        tempTributeVictim = null;

        if (needsTribute)
        {
            Debug.Log("Error: Tributes must be targeted!");
            CancelSummon();
        }
        else
        {
            SpawnModeBox();
        }
    }

    void SpawnTributeBox(string msg, bool isTribute)
    {
        SpawnBox(msg, "Yes", "No", () =>
        {
            Destroy(activeUIBox);

            if (isTribute && tempTributeVictim != null)
            {
                CmdPlayerDestroyCard(tempTributeVictim, 0);

                SpawnModeBox();
            }
        },
        () =>
        {
            Destroy(activeUIBox);
            CancelSummon();
        });
    }
    void FinalizeSummon(bool attackMode)
    {
        if (tempCard != null && tempSlot != null)
        {
            tempCard.transform.SetParent(tempSlot.transform);
            tempCard.transform.localPosition = new Vector3(0, 1.0f, 0);

            if (attackMode)
            {
                tempCard.transform.localRotation = Quaternion.Euler(90, 0, 0);
                tempCard.transform.localScale = new Vector3(0.01f, 0.0075f, 0.01f);
            }
            else
            {
                tempCard.transform.localRotation = Quaternion.Euler(90, 0, 90);
                tempCard.transform.localScale = new Vector3(0.0075f, 0.01f, 0.01f);
            }

            ThisCard cardScript = tempCard.GetComponent<ThisCard>();
            if (cardScript != null)
            {
                cardScript.CmdSetBattleMode(attackMode);
                cardScript.summoned = true;
            }

            GameObject gridGen = GameObject.Find("GridGenerator");
            if (gridGen != null)
            {
                GridBehavior gb = gridGen.GetComponent<GridBehavior>();
                gb.ShowSummonZone(tempCard);
            }
        }
    }
    public void CompleteSummonSequence()
    {
        if (tempCard != null && tempSlot != null)
        {
            string numberOnly = System.Text.RegularExpressions.Regex.Match(tempSlot.name, @"\d+").Value;
            int index = 0;
            if (int.TryParse(numberOnly, out int result)) index = result - 1;

            ThisCard genericEffect = tempCard.GetComponent<ThisCard>();

            CmdPlayCard(tempCard, index);

            if (genericEffect != null)
            {
                genericEffect.CmdSetBattleMode(genericEffect.attackmode);
                genericEffect.summoned = true;
            }

            if (tempCard.GetComponent<ThisCard>().id == 46) // Shadow Imp
            {
                // Printed text is "you can target..." -- unlike Rattlesnake
                // (below), this is optional, and the player never got a
                // deliberate activation click the way tribute/equip abilities
                // do (those are opted into by choosing a context-menu item),
                // so it needs its own Activate/Decline prompt before forcing
                // the player into targeting mode.
                GameObject shadowImpCard = tempCard;
                if (HasAnyValidMonsterEffectTarget("ShadowImp", shadowImpCard))
                {
                    SpawnBox("Use Shadow Imp's effect? Target a DARK attribute monster to give it +200 ATK until the end of the turn.", "Activate", "Decline",
                        () =>
                        {
                            Destroy(activeUIBox);
                            isTargeting = true;
                            activeMonsterEffectCard = shadowImpCard;
                            pendingMonsterEffect = "ShadowImp";
                            HighlightValidMonsterTargets("ShadowImp", shadowImpCard);
                            Debug.Log("Targeting Mode Started: Select a Dark Attribute Monster!");
                        },
                        () =>
                        {
                            Destroy(activeUIBox);
                            Debug.Log("Shadow Imp: Effect declined.");
                        }
                    );
                }
                else
                {
                    Debug.Log("Shadow Imp: No Dark attribute monster to target.");
                }
            }

            if (tempCard.GetComponent<ThisCard>().id == 51) // Rattlesnake
            {
                // Printed text is "you target..." (no "can") -- treated as a
                // mandatory on-summon effect, so it skips the Activate/Decline
                // prompt and goes straight to targeting, same as before.
                isTargeting = true;
                activeMonsterEffectCard = tempCard;
                pendingMonsterEffect = "Rattlesnake";
                HighlightValidMonsterTargets("Rattlesnake", tempCard);
                Debug.Log("Rattlesnake: choose a lit monster to move up to 3 squares.");
            }

            if (tempCard.GetComponent<ThisCard>().id == 56) // Aetherwing Butterfly
            {
                // Same reasoning as Shadow Imp: printed text is "you can
                // destroy...", and this on-summon trigger never gave the
                // player a deliberate activation click, so it needs its own
                // Activate/Decline prompt instead of forcing targeting mode.
                GameObject aetherwingCard = tempCard;
                if (HasValidAetherwingTarget())
                {
                    SpawnBox("Use Aetherwing Butterfly's effect? Destroy 1 Magic or Action card your opponent controls.", "Activate", "Decline",
                        () =>
                        {
                            Destroy(activeUIBox);
                            isTargeting = true;
                            activeMonsterEffectCard = aetherwingCard;
                            pendingMonsterEffect = "Aetherwing";
                            Debug.Log("Aetherwing Butterfly: Select an Enemy Magic/Action card to destroy!");
                        },
                        () =>
                        {
                            Destroy(activeUIBox);
                            Debug.Log("Aetherwing Butterfly: Effect declined.");
                        }
                    );
                }
                else
                {
                    Debug.Log("Aetherwing Butterfly: No enemy Magic/Action card to destroy.");
                }
            }

            nomoresummons = true;
            tempCard = null;
            tempSlot = null;
        }
    }
    void SpawnModeBox()
    {
        SpawnBox("Select Battle Mode", "Attack", "Defense",
            () => { Destroy(activeUIBox); FinalizeSummon(true); },
            () => { Destroy(activeUIBox); FinalizeSummon(false); }
        );
    }

    // Shown to the attacking player while the defender decides whether to
    // spring a trap, so a paused attack doesn't look like a dead click.
    GameObject waitingBox;

    [TargetRpc]
    public void TargetShowWaitingForTrap(NetworkConnection target, bool show)
    {
        WaitingForTrapAnswer = show;
        if (waitingBox != null) Destroy(waitingBox);
        waitingBox = null;
        if (!show || ConfirmationBoxPrefab == null || Canvas == null) return;

        waitingBox = Instantiate(ConfirmationBoxPrefab, Canvas.transform);
        waitingBox.transform.localPosition = Vector3.zero;
        waitingBox.transform.localScale = Vector3.one;

        Text txt = waitingBox.transform.Find("MessageText")?.GetComponent<Text>();
        if (txt == null) txt = waitingBox.GetComponentInChildren<Text>();
        if (txt != null) txt.text = "Your opponent is deciding whether to activate a trap...";

        foreach (Button b in waitingBox.GetComponentsInChildren<Button>(true))
            b.gameObject.SetActive(false);
    }

    void SpawnBox(string message, string yesLabel, string noLabel, UnityEngine.Events.UnityAction yesAction, UnityEngine.Events.UnityAction noAction)
    {
        if (activeUIBox != null) Destroy(activeUIBox);

        activeUIBox = Instantiate(ConfirmationBoxPrefab, Canvas.transform);

        activeUIBox.transform.localPosition = Vector3.zero;
        activeUIBox.transform.localScale = Vector3.one;

        Text txt = activeUIBox.transform.Find("MessageText")?.GetComponent<Text>();
        if (txt == null) txt = activeUIBox.GetComponentInChildren<Text>();
        if (txt != null) txt.text = message;

        Button btn1 = activeUIBox.transform.Find("YesButton")?.GetComponent<Button>();
        if (btn1 == null) btn1 = activeUIBox.transform.Find("Button1")?.GetComponent<Button>();

        Button btn2 = activeUIBox.transform.Find("NoButton")?.GetComponent<Button>();
        if (btn2 == null) btn2 = activeUIBox.transform.Find("Button2")?.GetComponent<Button>();

        if (btn1 != null)
        {
            btn1.onClick.RemoveAllListeners();
            btn1.onClick.AddListener(yesAction);
            Text btnTxt = btn1.GetComponentInChildren<Text>();
            if (btnTxt) btnTxt.text = yesLabel;
        }

        if (btn2 != null)
        {
            btn2.onClick.RemoveAllListeners();
            btn2.onClick.AddListener(noAction);
            Text btnTxt = btn2.GetComponentInChildren<Text>();
            if (btnTxt) btnTxt.text = noLabel;
        }
    }

    public void CancelSummon()
    {
        if (tempCard != null)
        {
            DragDrop dd = tempCard.GetComponent<DragDrop>();
            if (dd != null) dd.ReturnToHand();
        }
        tempCard = null;
        tempSlot = null;
    }

    void SendCardToGraveyardPile(GameObject card, GameObject yard)
    {
        if (yard != null)
        {
            card.transform.SetParent(yard.transform);

            int stackIndex = yard.transform.childCount - 1; 
            float baseLift = 1f; 
            float heightOffset = baseLift + (stackIndex * 0.01f);

            card.transform.localPosition = new Vector3(0, heightOffset, 0);
            card.transform.localRotation = Quaternion.Euler(90, 0, 0);
            
            card.transform.localScale = new Vector3(0.01f, 0.0075f, 0.01f);

            // The Graveyard is public: a card destroyed while face-down (a set
            // Action card) is revealed to both players.
            ThisCard gyCard = card.GetComponent<ThisCard>();
            if (gyCard != null) { gyCard.cardBack = false; gyCard.faceup = true; }
            ThisMagic gyMagic = card.GetComponent<ThisMagic>();
            if (gyMagic != null) { gyMagic.cardBack = false; gyMagic.faceup = true; }
            ThisAction gyAction = card.GetComponent<ThisAction>();
            if (gyAction != null)
            {
                gyAction.cardBack = false;
                gyAction.faceup = true;
            }
            CanvasGroup gyGroup = card.GetComponent<CanvasGroup>();
            if (gyGroup != null) gyGroup.alpha = 1f;

            Collider[] cardColliders = card.GetComponentsInChildren<Collider>(true);
            foreach (Collider cardCollider in cardColliders)
            {
                cardCollider.enabled = false;
            }

            LabyrinthObject[] allTokens = FindObjectsOfType<LabyrinthObject>();
            
            foreach (LabyrinthObject token in allTokens)
            {
                if (token.card == card)
                {
                    if (token.hasAuthority || isServer)
                    {
                        
                        if (hasAuthority)
                        {
                            CmdDestroyToken(token.gameObject);
                        }
                    }
                }
            }
        }
    }

    [Command]
    public void CmdDestroyToken(GameObject token)
    {
        // Only a player's own monster (a tributed one whose card just went to
        // the Graveyard) can be removed this way.
        if (token == null || !OwnedByCaller(token)) return;
        LabyrinthObject monster = token.GetComponent<LabyrinthObject>();
        if (monster != null) monster.ServerDestroyWithVanish();
        else NetworkServer.Destroy(token);
    }

    [System.Serializable]
    public class GraveyardEntry
    {
        public string cardName;
        public string category; // "Monster" | "Spell" | "Action"
        public Sprite icon;
        public GameObject cardObject; // needed so a tile click can resolve back to the actual card (e.g. Spooky Man's revival choice)
    }

    // Spooky Man: which death square is awaiting a revival pick, and the
    // star ceiling a graveyard monster must be under to qualify. Non-null
    // means the graveyard inspector's PlayerColumn is currently offering a
    // revival choice instead of just being a read-only view.
    private string pendingRevivalTile;
    private int pendingRevivalMinStars;

    private List<GraveyardEntry> GatherGraveyardEntries(GameObject yard)
    {
        List<GraveyardEntry> entries = new List<GraveyardEntry>();

        if (yard == null) return entries;
        if (yard.transform.childCount == 0) return entries;

        foreach (Transform child in yard.transform)
        {
            if (child == null) continue;

            ThisCard monster = child.GetComponent<ThisCard>();
            if (monster != null)
            {
                entries.Add(new GraveyardEntry { cardName = monster.cardName, category = "Monster", icon = monster.thisSprite, cardObject = child.gameObject });
                continue;
            }

            ThisMagic spell = child.GetComponent<ThisMagic>();
            if (spell != null)
            {
                entries.Add(new GraveyardEntry { cardName = spell.magicName, category = "Spell", icon = spell.thisSprite, cardObject = child.gameObject });
                continue;
            }

            ThisAction action = child.GetComponent<ThisAction>();
            if (action != null)
            {
                entries.Add(new GraveyardEntry { cardName = action.cardName, category = "Action", icon = action.thisImage, cardObject = child.gameObject });
                continue;
            }
        }

        return entries;
    }

    public void OpenGraveyardInspector()
    {
        List<GraveyardEntry> myGraveyard = GatherGraveyardEntries(PlayerYard);
        List<GraveyardEntry> enemyGraveyard = GatherGraveyardEntries(EnemyYard);

        DisplayGraveyardInspector(myGraveyard, enemyGraveyard);
    }

    private void DisplayGraveyardInspector(List<GraveyardEntry> mine, List<GraveyardEntry> enemy)
    {
        if (GraveyardInspectorPanelPrefab == null || Canvas == null) return;

        if (activeGraveyardPanel != null) Destroy(activeGraveyardPanel);

        activeGraveyardPanel = Instantiate(GraveyardInspectorPanelPrefab, Canvas.transform);
        activeGraveyardPanel.transform.localPosition = Vector3.zero;
        activeGraveyardPanel.transform.localScale = Vector3.one;

        // Leave the card zoom (left edge of the screen) uncovered, so hovering
        // a graveyard card can show it there: trim the panel's left side only.
        RectTransform panelRect = activeGraveyardPanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x - 260f, panelRect.sizeDelta.y);
            panelRect.anchoredPosition += new Vector2(130f, 0f);
        }

        Text playerHeader = activeGraveyardPanel.transform.Find("PlayerColumn/PlayerHeaderText")?.GetComponent<Text>();
        if (playerHeader != null) playerHeader.text = pendingRevivalTile != null ? "Select an Undead monster to revive!" : "Your Graveyard";

        PopulateGraveyardColumn(activeGraveyardPanel.transform.Find("PlayerColumn"), mine, true);
        PopulateGraveyardColumn(activeGraveyardPanel.transform.Find("EnemyColumn"), enemy, false);

        Button closeBtn = activeGraveyardPanel.transform.Find("CloseButton")?.GetComponent<Button>();
        if (closeBtn != null)
        {
            closeBtn.onClick.RemoveAllListeners();
            closeBtn.onClick.AddListener(() =>
            {
                pendingRevivalTile = null; // closing while a revival choice is pending declines it
                Destroy(activeGraveyardPanel);
                activeGraveyardPanel = null;
            });
        }
    }

    private Color GetGraveyardCategoryColor(string category)
    {
        if (category == "Monster") return new Color(1f, 0.8110068f, 0f);
        if (category == "Spell") return new Color(0.07450981f, 0.5803922f, 0.45098042f);
        if (category == "Action") return new Color(0.5f, 0f, 0.5f);
        return Color.white;
    }

    private void PopulateGraveyardColumn(Transform column, List<GraveyardEntry> entries, bool isPlayerColumn)
    {
        if (column == null) return;

        Transform content = column.Find("ScrollView/Viewport/Content");
        if (content == null) return;

        for (int i = content.childCount - 1; i >= 0; i--)
        {
            Destroy(content.GetChild(i).gameObject);
        }

        Text emptyText = column.Find("EmptyText")?.GetComponent<Text>();
        if (emptyText != null) emptyText.gameObject.SetActive(entries.Count == 0);

        if (GraveyardCardTilePrefab == null) return;

        bool revivalPending = isPlayerColumn && pendingRevivalTile != null;

        foreach (GraveyardEntry entry in entries)
        {
            GameObject tile = Instantiate(GraveyardCardTilePrefab, content);
            tile.transform.localScale = Vector3.one;

            Image border = tile.GetComponent<Image>();
            if (border != null) border.color = GetGraveyardCategoryColor(entry.category);

            Image icon = tile.transform.Find("Icon")?.GetComponent<Image>();
            if (icon != null && entry.icon != null) icon.sprite = entry.icon;

            Text label = tile.transform.Find("NameLabel")?.GetComponent<Text>();
            if (label != null) label.text = entry.cardName;

            // Hovering a tile shows that card in the zoom panel, like hovering
            // a card on the field.
            GraveyardTileHover hover = tile.GetComponent<GraveyardTileHover>();
            if (hover == null) hover = tile.AddComponent<GraveyardTileHover>();
            hover.card = entry.cardObject;

            if (!revivalPending) continue;

            ThisCard tc = entry.cardObject != null ? entry.cardObject.GetComponent<ThisCard>() : null;
            bool eligible = tc != null && tc.currentTypes.Contains(Type.Undead) && tc.stars < pendingRevivalMinStars;

            if (eligible)
            {
                GameObject capturedCard = entry.cardObject;
                Button btn = tile.GetComponent<Button>();
                if (btn == null) btn = tile.AddComponent<Button>();
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() =>
                {
                    string tileName = pendingRevivalTile;
                    pendingRevivalTile = null;
                    CmdResolveSpookyManRevival(capturedCard, tileName, FirstFreePlayerSocket());
                    Destroy(activeGraveyardPanel);
                    activeGraveyardPanel = null;
                });
            }
            else
            {
                // Dim tiles that don't qualify so the eligible ones read as clickable.
                if (border != null) { Color c = border.color; c.a *= 0.3f; border.color = c; }
                if (icon != null) { Color c = icon.color; c.a *= 0.35f; icon.color = c; }
                if (label != null) { Color c = label.color; c.a *= 0.4f; label.color = c; }
            }
        }
    }

    // Server-side: turns left until the next chest (0 = none pending).
    static int treasureRespawnCountdown;

    [ClientRpc]
    void RpcTreasureCountdown(int turns)
    {
        UIManager.treasureCountdown = turns;
        if (UIManager != null) UIManager.updateTurnText();
    }

    public void ServerSpawnTreasure()
    {
        if (!NetworkServer.active) return;

        // Middle rows, avoiding a square a monster is standing on (a chest is
        // only collected by moving onto it).
        GridBehavior grid = FindGridBehavior();
        int rX = Random.Range(0, 11);
        int rY = Random.Range(6, 10);
        for (int attempt = 0; attempt < 30 && grid != null && grid.gridArray != null; attempt++)
        {
            GameObject candidate = grid.gridArray[rX, rY];
            if (candidate != null && candidate.GetComponentInChildren<LabyrinthObject>() == null) break;
            rX = Random.Range(0, 11);
            rY = Random.Range(6, 10);
        }

        Debug.Log($"[SERVER] Spawning Treasure at Grid Coordinates: {rX}, {rY}");

        Vector3 spawnPos = Vector3.zero;
        GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");

        if (gridGen != null)
        {
            foreach (Transform child in gridGen.transform)
            {
                GridStat stat = child.GetComponent<GridStat>();
                if (stat != null && stat.x == rX && stat.y == rY)
                {
                    spawnPos = child.position;
                    break;
                }
            }
        }

        if (TreasureChestPrefab != null)
        {
            GameObject chest = Instantiate(TreasureChestPrefab, spawnPos, Quaternion.identity);

            TreasureChest chestScript = chest.GetComponent<TreasureChest>();
            if (chestScript != null)
            {
                chestScript.gridX = rX;
                chestScript.gridY = rY;
                chestScript.tileColor = TreasureTileColor;
            }

            NetworkServer.Spawn(chest);
        }
    }

    // Not [Server]-attributed: Mirror's weaver produces invalid IL for this
    // method on this Unity/Mirror combo once its body references the new
    // SpecialSummonOrDrawLabyrinthMonster coroutine (same class of issue hit
    // earlier with OnStartServer/ServerSpawnTreasure and
    // ServerOfferSpookyManRevival), so this guards manually instead.
    public void ServerCollectTreasure(GameObject chest)
    {
        if (!NetworkServer.active) return;

        GridStat tileStat = chest.GetComponentInParent<GridStat>();
        LabyrinthObject collector = (tileStat != null) ? tileStat.GetComponentInChildren<LabyrinthObject>() : null;

        NetworkServer.Destroy(chest);

        // Roll a die: a new chest appears that many turns from now.
        treasureRespawnCountdown = Random.Range(1, 7);
        RpcTreasureCountdown(treasureRespawnCountdown);

        List<KeyValuePair<string, int>> labyrinthPool = new List<KeyValuePair<string, int>>();
        foreach (Card c in CardDataBase.cardList)
            if (c.id > 0 && c.type == Type.Labyrinth) labyrinthPool.Add(new KeyValuePair<string, int>("Monster", c.id));

        foreach (Magic m in MagicDataBase.magicList)
            if (m.id > 0 && m.magicType == MagicType.Labyrinth) labyrinthPool.Add(new KeyValuePair<string, int>("Magic", m.id));

        if (labyrinthPool.Count > 0)
        {
            var choice = labyrinthPool[Random.Range(0, labyrinthPool.Count)];

            if (choice.Key == "Magic" && choice.Value == 15) // Labyrinth Love
            {
                StartCoroutine(AutoplayLabyrinthLove(choice.Value, collector));
                return;
            }

            if (choice.Key == "Monster") StartCoroutine(SpecialSummonOrDrawLabyrinthMonster(choice.Value));
            else StartCoroutine(DrawSpecificMagic(choice.Value));
        }
    }
    // Every Type.Labyrinth monster (Labyrinth Minotaur, Labyrinth Shield, ...)
    // shares this same printed effect: "Once picked up: Special Summon this
    // card to your base. If you do not have an open zone add it to your
    // hand instead." Picked up here means drawn from the treasure-chest
    // labyrinthPool above, not a normal draw.
    IEnumerator SpecialSummonOrDrawLabyrinthMonster(int cardId)
    {
        yield return new WaitForSeconds(0.5f); // matches DrawSpecificMagic's pacing

        GameObject cardObj = Instantiate(Card, Vector2.zero, Quaternion.identity);
        ThisCard cardScript = cardObj.GetComponent<ThisCard>();
        cardScript.thisId = cardId;
        NetworkServer.Spawn(cardObj, connectionToClient);

        serverPickupSummons.Add(cardObj.GetComponent<NetworkIdentity>().netId);

        // Give the new card a moment to reach the owner's machine and fill its
        // stats from thisId before the owner starts summoning it.
        yield return new WaitForSeconds(0.1f);

        // The CPU has no screen to pick a square on: it places it right away.
        CpuPlayer cpu = GetComponent<CpuPlayer>();
        if (cpu != null) { cpu.PlaceTreasureMonster(cardScript); yield break; }

        // The owner picks the Card Base square themselves, through the same
        // flow as a normal summon (their own slots, their own base row).
        TargetBeginPickupSummon(connectionToClient, cardObj);
    }

    [TargetRpc]
    void TargetBeginPickupSummon(NetworkConnection target, GameObject cardObj)
    {
        if (cardObj == null) return;

        GridBehavior gb = FindGridBehavior();
        int freeSlot = FirstFreePlayerSocket();
        if (gb == null || freeSlot < 0 || !gb.HasFreeSummonTile())
        {
            Debug.Log("Labyrinth pickup: No open zone, adding the monster to your hand.");
            CmdPickupToHand(cardObj);
            return;
        }

        tempCard = cardObj;
        tempSlot = PlayerSockets[freeSlot];

        // Same path as a normal summon: pick the battle mode (the card is
        // placed in the slot accordingly), then pick the Card Base square.
        // Read from the database: the card's own fields fill in on its next
        // Update, which may not have run yet on this machine.
        ThisCard cardScript = cardObj.GetComponent<ThisCard>();
        int id = cardScript != null ? cardScript.thisId : 0;
        Card data = CardDataBase.GetCard(id);
        string label = data != null
            ? $"{data.cardName} (ATK {data.atk} / DEF {data.def})"
            : "a monster";
        if (Canvas == null) Canvas = GameObject.Find("Canvas");
        SpawnBox("Treasure! You found " + label + ". Summon it in which mode?", "Attack", "Defense",
            () => { Destroy(activeUIBox); FinalizeSummon(true); },
            () => { Destroy(activeUIBox); FinalizeSummon(false); });
    }

    [Command]
    void CmdPickupToHand(GameObject cardObj)
    {
        if (cardObj == null || !OwnedByCaller(cardObj)) return;
        ServerShowInHand(cardObj);
    }

    // A picked-up Labyrinth monster that couldn't be summoned goes to the hand,
    // where it's a normal card from now on.
    public void ServerShowInHand(GameObject cardObj)
    {
        if (!NetworkServer.active || cardObj == null) return;
        serverPickupSummons.Remove(cardObj.GetComponent<NetworkIdentity>().netId);
        RpcShowCard(cardObj, "Dealt", 0);
    }

    // The requested slot, unless another card already sits in it on this
    // screen (the index can come from the other player's machine, whose
    // slots differ), in which case the first free slot.
    Transform PickSocket(List<GameObject> sockets, int index, GameObject card)
    {
        if (sockets == null || sockets.Count == 0) return null;
        System.Func<GameObject, bool> isFree = s =>
        {
            if (s == null) return false;
            foreach (Transform child in s.transform)
                if (child.gameObject != card && (child.GetComponent<ThisCard>() != null || child.GetComponent<ThisMagic>() != null || child.GetComponent<ThisAction>() != null))
                    return false;
            return true;
        };

        if (index >= 0 && index < sockets.Count && isFree(sockets[index])) return sockets[index].transform;
        foreach (GameObject s in sockets) if (isFree(s)) return s.transform;
        return index >= 0 && index < sockets.Count && sockets[index] != null ? sockets[index].transform : null;
    }

    int FirstFreePlayerSocket()
    {
        for (int i = 0; i < PlayerSockets.Count; i++)
        {
            if (PlayerSockets[i] == null) continue;
            bool occupied = false;
            foreach (Transform child in PlayerSockets[i].transform)
            {
                if (child.GetComponent<ThisCard>() != null || child.GetComponent<ThisMagic>() != null || child.GetComponent<ThisAction>() != null)
                { occupied = true; break; }
            }
            if (!occupied) return i;
        }
        return -1;
    }

    IEnumerator DrawSpecificMagic(int magicId)
    {
        yield return new WaitForSeconds(0.5f);
        GameObject magicObj = Instantiate(Magic, Vector2.zero, Quaternion.identity);
        magicObj.GetComponent<ThisMagic>().thisId = magicId;
        NetworkServer.Spawn(magicObj, connectionToClient);
        RpcShowCard(magicObj, "Dealt", 0);
    }

    IEnumerator AutoplayLabyrinthLove(int magicId, LabyrinthObject collector)
    {
        GameObject magicObj = Instantiate(Magic, Vector2.zero, Quaternion.identity);
        ThisMagic magicScript = magicObj.GetComponent<ThisMagic>();
        magicScript.thisId = magicId;
        NetworkServer.Spawn(magicObj, connectionToClient);

        int targetSlotIndex = 0;
        for (int i = 0; i < PlayerActionSockets.Count; i++)
        {
            if (PlayerActionSockets[i].transform.childCount == 0)
            {
                targetSlotIndex = i;
                break;
            }
        }

        RpcShowCard(magicObj, "Played", targetSlotIndex);

        yield return new WaitForSeconds(1.5f);

        if (collector != null)
        {
            ThisCard stats = collector.card.GetComponent<ThisCard>();
            int gainAmount = Mathf.Max(stats.actualATK, stats.actualDEF);
            RpcGMChangeLP(-gainAmount, 0);
            Debug.Log($"Autoplay: Labyrinth Love healed {gainAmount}!");
        }

        yield return new WaitForSeconds(0.5f);

        RpcShowCard(magicObj, "PlayerDestroyed", 0);
    }
    [Command]
    public void CmdExecuteMagicEffect(GameObject magicCard, GameObject targetMonster, int slotIndex)
    {
        ServerExecuteMagicEffect(magicCard, targetMonster);
    }

    public void ServerExecuteMagicEffect(GameObject magicCard, GameObject targetMonster)
    {
        if (!NetworkServer.active || magicCard == null || targetMonster == null) return;
        ThisMagic magicScript = magicCard.GetComponent<ThisMagic>();
        LabyrinthObject monsterScript = targetMonster.GetComponent<LabyrinthObject>();

        if (magicScript == null || monsterScript == null) return;
        if (ServerReject("Magic " + magicScript.magicName, MagicProblem(magicCard, magicScript, monsterScript)))
        {
            // Its target is gone or no longer valid: the card fizzles (and
            // counts as used, so it can't be played again from the Graveyard).
            if (OwnedByCaller(magicCard))
            {
                serverResolvedMagic.Add(magicCard.GetComponent<NetworkIdentity>().netId);
                RpcShowCard(magicCard, "PlayerDestroyed", 0);
            }
            return;
        }
        serverResolvedMagic.Add(magicCard.GetComponent<NetworkIdentity>().netId);
        ServerAnnounce(magicCard); // (an equip dragged onto a monster skips the "played" step)
        magicScript.lastTargetedMonster = monsterScript.card;

        switch (magicScript.targetType)
        {
            case MagicTargetType.EnemyAttack:
                monsterScript.attackMode = false;
                RpcShowCard(monsterScript.card, "ChangeDefense", 0);
                break;

            case MagicTargetType.EnemyDefense:
                monsterScript.attackMode = true;
                RpcShowCard(monsterScript.card, "ChangeAttack", 0);
                break;

            case MagicTargetType.AnyEnemy:
                if (magicScript.id == 9) // Exhaust
                {
                    RpcApplyTempAtk(monsterScript.card, -400);
                    Debug.Log($"Exhaust Activated! {targetMonster.name} loses 400 ATK until the end of the turn.");
                }
                else
                {
                    RpcShowCard(monsterScript.card, "OpponentDestroyed", 0);
                    monsterScript.ServerDestroyWithVanish();
                }
                break;

            case MagicTargetType.AnyAlly:
                if (magicScript.equip)
                {
                    GameObject monsterCardObj = monsterScript.card;
                    if (monsterCardObj != null)
                    {
                        ThisCard thisCardScript = monsterCardObj.GetComponent<ThisCard>();

                        bool typedArmor = ThisMagic.TryGetRequiredEquipType(magicScript.id, out Type requiredType);
                        if (thisCardScript != null && typedArmor && !thisCardScript.currentTypes.Contains(requiredType))
                        {
                            Debug.Log($"{magicScript.magicName} can only equip a {requiredType} monster.");
                            thisCardScript = null;
                            RpcShowCard(magicCard, "PlayerDestroyed", 0);
                        }

                        if (thisCardScript != null)
                        {
                            thisCardScript.boost += magicScript.equipBoost;
                            if (typedArmor)
                            {
                                thisCardScript.defBoost += magicScript.equipBoost;
                                RpcShowCard(monsterCardObj, "EquipDefBoost", magicScript.equipBoost);
                            }

                            thisCardScript.equippedTo = magicCard;
                            magicScript.equippedTo = monsterCardObj;

                            NetworkIdentity monsterNi = monsterCardObj.GetComponent<NetworkIdentity>();
                            Debug.Log("[CmdExecuteMagicEffect] Equipped " + magicScript.magicName + " to " + monsterCardObj.name
                                + " (netId=" + (monsterNi != null ? monsterNi.netId.ToString() : "none") + ", cardName=" + thisCardScript.cardName + ")"
                                + " | target.summoned=" + thisCardScript.summoned + " target.beInGraveyard=" + thisCardScript.beInGraveyard
                                + " | magicScript.canBeDestroyed=" + magicScript.canBeDestroyed + " magicScript.activated=" + magicScript.activated + " magicScript.activationcomplete=" + magicScript.activationcomplete + " drawX=" + magicScript.drawX);

                            RpcShowCard(monsterCardObj, "EquipBoost", magicScript.equipBoost);
                        }
                    }
                }
                else if (magicScript.id == 17) // Sprint Boost
                {
                    monsterScript.moveRange += 4;
                    serverSprintMonster = targetMonster;
                    RpcActivateSprintBoost(targetMonster);
                }
                break;

            case MagicTargetType.AnyUnit:
                if (magicScript.equip)
                {
                    GameObject monsterCardObj = monsterScript.card;
                    ThisCard thisCardScript = (monsterCardObj != null) ? monsterCardObj.GetComponent<ThisCard>() : null;

                    if (thisCardScript != null) thisCardScript.equippedTo = magicCard;
                    magicScript.equippedTo = monsterCardObj;

                    if (magicScript.id == 18) // Mechanical Legs
                    {
                        magicScript.removedImmobile = monsterScript.isImmobile;
                        monsterScript.isImmobile = false;
                        if (thisCardScript != null) thisCardScript.isImmobile = false;

                        if (monsterCardObj != null) RpcShowCard(monsterCardObj, "RemoveImmobile", 0);

                        Debug.Log($"Equipped Mechanical Legs. {targetMonster.name} can now move!");
                    }

                    else if (magicScript.id == 19 || magicScript.id == 20)
                    {
                        int starChange = 0;

                        if (magicScript.id == 19) // Fleetfoot Blessing
                        {
                            monsterScript.moveRange += 2;
                            starChange = 2;
                        }
                        else if (magicScript.id == 20) // Weighted Shackles
                        {
                            // -2 squares, but a monster always keeps at least 1:
                            // the change applied (and sent to every screen) is
                            // only what it actually loses.
                            int slowed = Mathf.Max(1, monsterScript.moveRange - 2);
                            starChange = slowed - monsterScript.moveRange;
                            monsterScript.moveRange = slowed;
                        }

                        if (thisCardScript != null)
                        {
                            thisCardScript.stars = Mathf.Max(1, thisCardScript.stars + starChange);
                        }
                        magicScript.appliedStarChange = starChange; // undone exactly on unequip

                        if (monsterCardObj != null) RpcShowCard(monsterCardObj, "ChangeStars", starChange);

                        Debug.Log($"Equipped {magicScript.name} to {targetMonster.name}. Move Range changed by {starChange}");
                    }
                }
                else if (magicScript.id == 16) // Labyrinth Dice
                {
                    GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");

                    if (gridGen != null)
                    {
                        List<GridStat> validTiles = new List<GridStat>();

                        foreach (Transform child in gridGen.transform)
                        {
                            GridStat tile = child.GetComponent<GridStat>();

                            if (tile != null && tile.y > 0 && tile.y < 15)
                            {
                                if (child.GetComponentInChildren<LabyrinthObject>() == null)
                                {
                                    validTiles.Add(tile);
                                }
                            }
                        }

                        if (validTiles.Count > 0)
                        {
                            GridStat randomTile = validTiles[Random.Range(0, validTiles.Count)];

                            monsterScript.ServerMoveToTile(randomTile.gameObject.name);

                            Debug.Log($"Labyrinth Dice tossed {targetMonster.name} to {randomTile.gameObject.name}!");
                        }
                        else
                        {
                            Debug.LogWarning("No empty tiles found for Labyrinth Dice!");
                        }
                    }
                }
                break;
        }

        if (!magicScript.equip)
        {
            RpcShowCard(magicCard, "PlayerDestroyed", 0);
        }
    }

    string MagicProblem(GameObject magicCard, ThisMagic magic, LabyrinthObject target)
    {
        string turn = ServerTurnProblem();
        if (turn != null) return turn;
        if (!OwnedByCaller(magicCard)) return "not this player's card";
        // The host's own record of used spells (a card's beInGraveyard flag is
        // set locally on each screen and isn't reliable here).
        if (serverResolvedMagic.Contains(magicCard.GetComponent<NetworkIdentity>().netId)) return "that card was already used";

        bool isEnemy = target.connectionToClient != connectionToClient;
        switch (magic.targetType)
        {
            case MagicTargetType.EnemyAttack: if (!isEnemy || !target.attackMode) return "needs an enemy monster in Attack position"; break;
            case MagicTargetType.EnemyDefense: if (!isEnemy || target.attackMode) return "needs an enemy monster in Defense position"; break;
            case MagicTargetType.AnyEnemy: if (!isEnemy) return "needs an enemy monster"; break;
            case MagicTargetType.AnyAlly: if (isEnemy) return "needs one of your own monsters"; break;
            case MagicTargetType.UnmovedAlly: if (isEnemy || target.hasMovedThisTurn) return "needs one of your monsters that hasn't moved"; break;
        }
        return null;
    }

    [ClientRpc]
    public void RpcActivateSprintBoost(GameObject target)
    {
        sprintBoostActive = true;
        sprintBoostTarget = target;

        Debug.Log($"Sprint Boost Activated! {target.name} has +4 squares. Others are locked.");
    }
    public void CancelTileTargeting()
    {
        isTargetingTile = false;
        teleportMonsterCandidate = null;

        if (activeMagicCard != null)
        {
            CmdPlayerDestroyCard(activeMagicCard, 0);
        }

        activeMagicCard = null;

        foreach (LabyrinthTile tile in FindObjectsOfType<LabyrinthTile>())
            if (tile.isHighlighted) tile.StopGlowBlock();

        GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
        if (gridGen != null)
        {
            gridGen.GetComponent<GridBehavior>().ResetTileColors();
        }
    }

    void HighlightTeleportTiles(LabyrinthObject monster)
    {
        GameObject gridGen = GameObject.Find("GridGenerator(Clone)") ?? GameObject.Find("GridGenerator");
        if (gridGen == null) return;

        GridStat monsterTile = monster.GetComponentInParent<GridStat>();
        if (monsterTile == null) return;

        foreach (Transform child in gridGen.transform)
        {
            GridStat tile = child.GetComponent<GridStat>();
            if (tile != null)
            {
                GridBehavior tpGrid = FindGridBehavior();
                if (tile.x == monsterTile.x && Mathf.Abs(tile.y - monsterTile.y) > 0 && Mathf.Abs(tile.y - monsterTile.y) <= 3
                    && (tpGrid == null || !tpGrid.IsEnemyBaseSquare(monster, tile.x, tile.y)))
                {
                    // Lit like a normal move (the old tint only reached the
                    // tile's base, which the Quad on top hides).
                    LabyrinthTile lt = child.GetComponent<LabyrinthTile>();
                    if (lt != null && child.GetComponentInChildren<LabyrinthObject>() == null) lt.GlowBlock();
                }
            }
        }
    }

    [Command]
    public void CmdTeleportMonster(GameObject magicCard, GameObject monster, string targetTileName)
    {
        ServerTeleportMonster(magicCard, monster, targetTileName);
    }

    // Server-side Teleport, Fatal Square and Labyrinth Morph (the commands, and
    // the CPU player). Same rule checks either way.
    public void ServerTeleportMonster(GameObject magicCard, GameObject monster, string targetTileName)
    {
        if (!NetworkServer.active) return;
        LabyrinthObject monsterScript = monster != null ? monster.GetComponent<LabyrinthObject>() : null;
        if (magicCard == null || !OwnedByCaller(magicCard)) return;
        bool teleportOk = !ServerReject("Teleport", TeleportProblem(magicCard, monsterScript, targetTileName));
        serverResolvedMagic.Add(magicCard.GetComponent<NetworkIdentity>().netId); // used either way
        if (teleportOk) monsterScript.ServerMoveToTile(targetTileName);

        // Used up, like every other targeted magic (this used to re-"play"
        // the card into action slot 0).
        RpcShowCard(magicCard, "PlayerDestroyed", 0);
    }

    // Teleport: one of your monsters that hasn't moved, straight up or down
    // 1-3 squares, onto an empty square outside the opponent's Card Base.
    string TeleportProblem(GameObject magicCard, LabyrinthObject monster, string tileName)
    {
        string turn = ServerTurnProblem();
        if (turn != null) return turn;
        if (serverResolvedMagic.Contains(magicCard.GetComponent<NetworkIdentity>().netId)) return "that card was already used";
        if (monster == null || monster.connectionToClient != connectionToClient) return "needs one of your own monsters";
        if (monster.hasMovedThisTurn) return "that monster already moved";

        GridBehavior gb = FindGridBehavior();
        GridStat from = monster.GetComponentInParent<GridStat>();
        Transform tile = gb != null ? gb.transform.Find(tileName) : null;
        GridStat to = tile != null ? tile.GetComponent<GridStat>() : null;
        if (from == null || to == null) return "unknown square";
        int dy = Mathf.Abs(to.y - from.y);
        if (to.x != from.x || dy < 1 || dy > 3) return "too far";
        if (tile.GetComponentInChildren<LabyrinthObject>() != null) return "that square is taken";
        if (gb.IsEnemyBaseSquare(monster, to.x, to.y)) return "can't enter the opponent's Card Base";
        return null;
    }

    void CalculateBoardAuras()
    {
        LabyrinthObject[] allMonsters = FindObjectsOfType<LabyrinthObject>();
        ThisMagic[] allMagics = FindObjectsOfType<ThisMagic>();
        ThisCard[] allCards = FindObjectsOfType<ThisCard>();

        int myCardCount = 0;
        bool smallogIsOnField = false;
        int plantGraveyardCount = 0;

        foreach (var magic in allMagics)
        {
            if (magic.hasAuthority && magic.activated && !magic.beInGraveyard) myCardCount++;
        }

        foreach (var m in allMonsters)
        {
            if (m.hasAuthority) myCardCount++;
            if (m.monsterID == 34) smallogIsOnField = true; // Check for Smallog
        }

        foreach (ThisCard card in allCards)
        {
            if (card.beInGraveyard && card.currentTypes.Contains(Type.Plant))
            {
                plantGraveyardCount++;
            }
        }

        foreach (var m in allMonsters)
        {
            if (!m.hasAuthority || m.card == null) continue;

            ThisCard tc = m.card.GetComponent<ThisCard>();
            if (tc == null) continue;

            int targetAuraAtk = tc.auraAtk;
            int targetAuraDef = tc.auraDef;
            bool hasAuraEffect = false;

            if (m.monsterID == 57) // Snalien
            {
                targetAuraAtk = (myCardCount == 1) ? 400 : 0;
                targetAuraDef = (myCardCount == 1) ? 200 : 0;
                hasAuraEffect = true;
            }
            else if (m.monsterID == 25) // Thorn Fairy
            {
                targetAuraAtk = plantGraveyardCount * 200;
                targetAuraDef = 0;
                hasAuraEffect = true;
            }
            else if (m.monsterID == 33) // Logigas
            {
                targetAuraAtk = smallogIsOnField ? 500 : 0;
                targetAuraDef = smallogIsOnField ? 500 : 0;
                hasAuraEffect = true;
            }

            if (hasAuraEffect && (tc.auraAtk != targetAuraAtk || tc.auraDef != targetAuraDef))
            {
                tc.auraAtk = targetAuraAtk;
                tc.auraDef = targetAuraDef;
                CmdUpdateAuraStats(m.card, targetAuraAtk, targetAuraDef);
            }
        }
    }

    [Command]
    public void CmdUpdateAuraStats(GameObject card, int auraAtk, int auraDef)
    {
        RpcUpdateAuraStats(card, auraAtk, auraDef);
    }

    [ClientRpc]
    public void RpcUpdateAuraStats(GameObject card, int auraAtk, int auraDef)
    {
        if (card != null)
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.auraAtk = auraAtk;
                tc.auraDef = auraDef;
            }
        }
    }

    [Command]
    public void CmdApplyTempAtk(GameObject card, int amount)
    {
        ServerApplyTempAtk(card, amount);
    }

    public void ServerApplyTempAtk(GameObject card, int amount)
    {
        if (!NetworkServer.active) return;
        if (ServerReject("ATK boost", ServerTurnProblem())) return;
        RpcApplyTempAtk(card, amount);
    }

    [ClientRpc]
    public void RpcApplyTempAtk(GameObject card, int amount)
    {
        if (card != null)
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.tempAtk += amount;
            }
        }
    }

    // Takes the new ABSOLUTE tempDef value, not a delta -- ClientRpc delivery
    // (even to the host's own local client) is queued to the next network
    // tick, not synchronous, so the caller already applies this same value
    // directly on the server's own object first (RpcApplyDemonLadyShred's
    // battleDefPenalty follows the same idempotent-absolute-set pattern for
    // the same reason). Using a delta here would double-count once this
    // eventually runs redundantly against that already-updated object.
    [ClientRpc]
    public void RpcApplyTempDef(GameObject card, int newTempDef)
    {
        if (card != null)
        {
            ThisCard tc = card.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.tempDef = newTempDef;
                tc.RecalculateStats();
            }
        }
    }

    [Command]
    public void CmdApplyPlagueDebuff(GameObject targetCard)
    {
        RpcApplyPlagueDebuff(targetCard);
    }

    [ClientRpc]
    public void RpcApplyPlagueDebuff(GameObject targetCard)
    {
        if (targetCard != null)
        {
            ThisCard tc = targetCard.GetComponent<ThisCard>();
            if (tc != null)
            {
                tc.plagueAtkLoss += 500;
                tc.plagueDefLoss += 500;

                Debug.Log($"{tc.cardName} was infected by the Plague and permanently lost 500 ATK & DEF!");
            }
        }
    }

    [Command]
    public void CmdForceMoveMonster(GameObject monsterToMove, string targetTileName)
    {
        ServerForceMoveMonster(monsterToMove, targetTileName);
    }

    public void ServerForceMoveMonster(GameObject monsterToMove, string targetTileName)
    {
        if (!NetworkServer.active) return;
        LabyrinthObject monsterScript = monsterToMove != null ? monsterToMove.GetComponent<LabyrinthObject>() : null;
        if (ServerReject("Rattlesnake move", ServerTurnProblem())) return;
        GridBehavior forceGrid = FindGridBehavior();
        Transform forceTile = forceGrid != null ? forceGrid.transform.Find(targetTileName) : null;
        GridStat forceStat = forceTile != null ? forceTile.GetComponent<GridStat>() : null;
        if (monsterScript == null || forceStat == null || forceTile.GetComponentInChildren<LabyrinthObject>() != null
            || forceGrid.IsEnemyBaseSquare(monsterScript, forceStat.x, forceStat.y))
        {
            Debug.Log("[SERVER] Rattlesnake move rejected: that square isn't free.");
            return;
        }
        if (monsterScript != null)
        {
            // Same server-side move as Teleport, so a dragged monster also
            // collects a treasure it lands on.
            monsterScript.ServerMoveToTile(targetTileName);

            Debug.Log($"[SERVER] Rattlesnake forced {monsterToMove.name} to move to {targetTileName}");
        }
    }

    [ClientRpc]
    public void RpcApplyDemonLadyShred(GameObject targetCard)
    {
        if (targetCard != null)
        {
            ThisCard tc = targetCard.GetComponent<ThisCard>();
            if (tc != null) tc.battleDefPenalty = 500;
        }
    }

    [ClientRpc]
    public void RpcResetDemonLadyShred(GameObject targetCard)
    {
        if (targetCard != null)
        {
            ThisCard tc = targetCard.GetComponent<ThisCard>();
            if (tc != null) tc.battleDefPenalty = 0;
        }
    }

    [Command]
    public void CmdSetFatalSquare(string tileName)
    {
        ServerSetFatalSquare(tileName);
    }

    public void ServerSetFatalSquare(string tileName)
    {
        if (!NetworkServer.active) return;
        if (ServerReject("Fatal Square", ServerTurnProblem())) return;
        GameObject tileObj = GameObject.Find(tileName);
        if (tileObj != null && tileObj.GetComponentInChildren<LabyrinthObject>() != null) { Debug.Log("[SERVER] Fatal Square rejected: the square isn't empty."); return; }

        if (tileObj != null)
        {
            GridStat gs = tileObj.GetComponent<GridStat>();
            if (gs != null)
            {
                gs.isFatalSquare = true;
                gs.trapDuration = 2;
                RpcShowTrapEffect(tileName);
            }
        }
    }

    [ClientRpc]
    void RpcShowTrapEffect(string tileName)
    {
        GameObject tileObj = GameObject.Find(tileName);
        LabyrinthTile lt = tileObj != null ? tileObj.GetComponent<LabyrinthTile>() : null;
        if (lt != null) lt.SetFatalMark(true);
    }

    [TargetRpc]
    public void TargetAskActivateTrap(NetworkConnection target, GameObject trapCard, GameObject attacker, GameObject defender)
    {
        string trapName = trapCard.GetComponent<ThisAction>().cardName;

        if (trapCard.GetComponent<ThisAction>().id == 1 && PlayerArea.transform.childCount == 0)
        {
            Debug.Log("Cannot activate Echo of Silence: Hand is empty!");
            CmdAnswerTrapPrompt(false, trapCard, attacker, defender);
            return;
        }

        string msg = (attacker != null) ? $"Opponent is attacking! Activate {trapName}?" : $"Start of turn! Activate {trapName}?";

        SpawnBox(msg, "Activate", "Decline",
            () =>
            {
                Destroy(activeUIBox);
                CmdAnswerTrapPrompt(true, trapCard, attacker, defender);
            },
            () =>
            {
                Destroy(activeUIBox);
                CmdAnswerTrapPrompt(false, trapCard, attacker, defender);
            }
        );
    }

    [Command]
    public void CmdAnswerTrapPrompt(bool wantsToActivate, GameObject trapCard, GameObject attacker, GameObject defender)
    {
        ServerAnswerTrapPrompt(wantsToActivate, trapCard, attacker, defender);
    }

    public void ServerAnswerTrapPrompt(bool wantsToActivate, GameObject trapCard, GameObject attacker, GameObject defender)
    {
        if (!NetworkServer.active) return;

        // A start-of-turn question answered: the game can carry on.
        if (attacker == null && trapCard != null
            && serverStartTrapPrompts.Remove(trapCard.GetComponent<NetworkIdentity>().netId)
            && serverStartTrapPrompts.Count == 0)
        {
            foreach (PlayerManager p in FindObjectsOfType<PlayerManager>())
                if (!p.IsCpu) p.TargetShowWaitingForTrap(p.connectionToClient, false);
        }
        // Each prompt is answered once: a double-click (or Decline after
        // cancelling Echo of Silence's discard) must not fight the battle twice.
        LabyrinthObject pausedAttacker = attacker != null ? attacker.GetComponent<LabyrinthObject>() : null;
        if (attacker != null && (pausedAttacker == null || !pausedAttacker.awaitingTrapAnswer)) return;

        ThisAction trapScript = trapCard != null ? trapCard.GetComponent<ThisAction>() : null;
        if (wantsToActivate && (trapScript == null || trapScript.connectionToClient != connectionToClient || !trapScript.IsSetOnField))
            wantsToActivate = false; // not this player's set trap (or already used): carry on without it

        if (wantsToActivate)
        {
            ThisAction actionScript = trapScript;

            // Echo of Silence's cost (discard 1 card) hasn't been paid yet at
            // this point -- CmdResolveEchoOfSilence reveals/plays the trap
            // once the discard is actually chosen. Doing it here too would
            // fire RpcShowCard("Played")/CmdGMCardPlayed() twice for a single
            // activation, double-incrementing GameManager.TurnOrder, and
            // would leave the trap stuck marked as played/beInGraveyard if
            // the player cancels the discard prompt instead of completing it.
            if (actionScript.id == 1) // Echo of Silence
            {
                CpuPlayer cpu = GetComponent<CpuPlayer>();
                if (cpu == null)
                {
                    TargetStartDiscardForEcho(connectionToClient, trapCard, attacker, defender);
                    return; // still paused until the discard is chosen
                }
                GameObject discard = cpu.ChooseDiscard();
                if (discard != null)
                {
                    ServerResolveEchoOfSilence(discard, trapCard, attacker, defender);
                    return;
                }
                wantsToActivate = false; // nothing to pay the cost with
            }
        }

        if (wantsToActivate)
        {
            ThisAction actionScript = trapScript;
            if (pausedAttacker != null) pausedAttacker.ServerHideTrapWaitMessage(); // still paused until the reveal is over

            RpcShowCard(trapCard, "Played", 0);
            ServerAnnounce(trapCard);
            actionScript.faceup = true;
            actionScript.beInGraveyard = true;

            if (actionScript.id == 4) // Last Stand Barrier
            {
                GameObject defenderCardObj = defender.GetComponent<LabyrinthObject>().card;
                ThisCard defenderCard = defenderCardObj.GetComponent<ThisCard>();
                RpcGMChangeBattlePosition(defenderCardObj, false);

                // "...gains DEF equal to its ATK until the end of this turn"
                // -- tempDef persists (reset alongside tempAtk in
                // RpcGMChangeTurn) so a second attack against this same
                // monster later in the turn still sees the DEF boost, not
                // just the single battle that triggered the trap.
                //
                // Applied directly on the server's own object (not just via
                // the RPC below) because the ServerResolveAttack call right
                // after this needs actualDEF to already reflect the boost --
                // ClientRpc delivery is queued to the next network tick even
                // for the host's own local client, so it wouldn't be visible
                // in time for this same battle.
                int newTempDef = defenderCard.tempDef + defenderCard.actualATK;
                defenderCard.tempDef = newTempDef;
                defenderCard.RecalculateStats();
                RpcApplyTempDef(defenderCardObj, newTempDef);
            }
            else if (actionScript.id == 3) // Honey Snare
            {
                Debug.Log("Honey Snare Activated! Locking down the board.");
                this.honeySnareActive = true;
            }

            if (pausedAttacker != null && defender != null)
                StartCoroutine(ResolveAfterReveal(pausedAttacker, defender, actionScript.id, trapCard));
            else
                RpcShowCard(trapCard, "PlayerDestroyed", 0);
        }
        else
        {
            Debug.Log("Player declined to use the trap.");
            if (pausedAttacker != null) pausedAttacker.ServerEndTrapPause();
            if (attacker != null && defender != null)
            {
                attacker.GetComponent<LabyrinthObject>().ServerResolveAttack(defender, false, 0);
            }
        }
    }

    [TargetRpc]
    public void TargetStartDiscardForEcho(NetworkConnection target, GameObject trap, GameObject attacker, GameObject defender)
    {
        isTargetingDiscard = true;
        pendingTrap = trap;
        pendingAttacker = attacker;
        pendingDefender = defender;
        Debug.Log("Echo of Silence: Select a card in your hand to discard!");
    }

    [Command]
    public void CmdResolveEchoOfSilence(GameObject discardedCard, GameObject trapCard, GameObject attacker, GameObject defender)
    {
        ServerResolveEchoOfSilence(discardedCard, trapCard, attacker, defender);
    }

    public void ServerResolveEchoOfSilence(GameObject discardedCard, GameObject trapCard, GameObject attacker, GameObject defender)
    {
        if (!NetworkServer.active) return;
        LabyrinthObject pausedAttacker = attacker != null ? attacker.GetComponent<LabyrinthObject>() : null;
        if (pausedAttacker == null || !pausedAttacker.awaitingTrapAnswer || discardedCard == null) return;
        pausedAttacker.ServerHideTrapWaitMessage(); // still paused until the reveal is over

        if (discardedCard.GetComponent<ThisCard>() != null) discardedCard.GetComponent<ThisCard>().beInGraveyard = true;
        if (discardedCard.GetComponent<ThisMagic>() != null) discardedCard.GetComponent<ThisMagic>().beInGraveyard = true;
        if (discardedCard.GetComponent<ThisAction>() != null) discardedCard.GetComponent<ThisAction>().beInGraveyard = true;

        RpcShowCard(discardedCard, "PlayerDestroyed", 0);

        RpcShowCard(trapCard, "Played", 0);
        ServerAnnounce(trapCard);
        ThisAction actionScript = trapCard.GetComponent<ThisAction>();
        if (actionScript != null)
        {
            actionScript.faceup = true;
            actionScript.beInGraveyard = true;
        }
        StartCoroutine(ResolveAfterReveal(pausedAttacker, defender, 1, trapCard));
    }
}
