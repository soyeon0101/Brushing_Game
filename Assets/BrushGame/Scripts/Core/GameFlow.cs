using System;
using UnityEngine;

namespace BrushGame
{
  /// <summary>
  ///   화면 전환의 유일한 기준. 화면들은 버튼 이벤트만 알리고, 어디로 갈지는 여기서 정한다.
  ///   첫 실행: 타이틀 → 보호자 동의 → 회원가입 → 나이 → 캐릭터 → 닉네임(프로필 생성) → 로비
  ///   이후:   타이틀 → 로비 (동의·가입 기록이 없는 예전 저장 파일은 동의·가입만 받고 로비로)
  ///   치료:   로비 → (처음 한 번만) 양치 동화(측정) → 환자 확인 → 카메라 준비 → 로딩 → 4구역 양치(구역마다 사진) → 완료 → 사진 액자 → 스티커 → 우주 항해 지도 → 로비
  /// </summary>
  public class GameFlow : MonoBehaviour
  {
    /// <summary>로비 스티커판 버튼 자리가 여는 화면 (BrushGame/Lobby 메뉴로 바꾸고 되돌린다)</summary>
    public enum StickerSlot { StickerBoard, PartnerRoom }

    /// <summary>로비 반짝 배지 버튼 자리가 여는 화면</summary>
    public enum BadgeSlot { BadgeBox, SpaceMap }

    [SerializeField] private GameCatalog _catalog;
    [Tooltip("카메라 준비·양치 화면에서만 보이는 카메라 영상")]
    [SerializeField] private GameObject _cameraFeed;

    [Header("화면")]
    [SerializeField] private TitleScreen _title;
    [Tooltip("보호자 동의 (개인정보, 카메라). 없으면 건너뛴다")]
    [SerializeField] private ConsentScreen _consent;
    [Tooltip("보호자 회원가입. 없으면 건너뛴다")]
    [SerializeField] private SignupScreen _signup;
    [SerializeField] private AgeSelectScreen _ageSelect;
    [SerializeField] private CharacterSelectScreen _characterSelect;
    [SerializeField] private NicknameScreen _nickname;
    [SerializeField] private LobbyScreen _lobby;
    [SerializeField] private PatientBookScreen _patientBook;
    [SerializeField] private PatientIntroScreen _patientIntro;
    [SerializeField] private CameraReadyScreen _cameraReady;
    [SerializeField] private LoadingScreen _loading;
    [SerializeField] private BrushingScreen _brushing;
    [SerializeField] private CompleteScreen _complete;
    [Tooltip("양치 사진 4장 액자. 완료 다음, 칭찬 도장 전에 열린다 (없으면 건너뛴다)")]
    [SerializeField] private PhotoFrameScreen _photoFrame;
    [SerializeField] private StickerScreen _stickers;
    [Tooltip("우주 항해 지도. 로비의 반짝 배지 버튼과 치료 후 스티커판 다음에 열린다")]
    [SerializeField] private SpaceMapScreen _spaceMap;
    [Tooltip("반짝 배지함. 배지 버튼 자리를 지도로 바꿔도 되돌릴 수 있게 씬에 남겨 둔다")]
    [SerializeField] private BadgeScreen _badges;
    [Tooltip("파트너 방 (로봇 친구)")]
    [SerializeField] private PartnerRoomScreen _partnerRoom;
    [Tooltip("양치로 넘기는 동화 (세계관 + 아이 양치 동작 측정). 처음 치료 시작을 누르면 환자 확인 전에 한 번. 없으면 건너뛴다")]
    [SerializeField] private BrushStoryScreen _story;
    [SerializeField] private GuardianSettingsPanel _settings;

    [Header("로비 버튼 자리 (BrushGame/Lobby 메뉴가 버튼 그림·글자와 함께 바꾼다)")]
    [SerializeField] private StickerSlot _stickerSlot = StickerSlot.StickerBoard;
    [SerializeField] private BadgeSlot _badgeSlot = BadgeSlot.SpaceMap;

    [Header("시연용 값 (빌드 표식 DEMO_BUILD가 있을 때만 쓴다. BrushGame/Demo 메뉴로 켜고 끈다)")]
    [Tooltip("구역별 양치 시간 (초, 소수 가능). 순서: 왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래. 보호자 설정 값 대신 쓴다. 0이면 닦자마자 구역이 끝난다")]
    [SerializeField] private float[] _demoZoneSecondsByZone = { 3f, 3f, 2f, 2f };
    [Tooltip("구역별 연출(입 보여 주기·확대·충치균 퇴치·축소) 시간 배율. 1 = 그대로, 0.5 = 절반. 앞 구역은 보여 주고 뒤 구역은 빨리")]
    [SerializeField] private float[] _demoZoneFxScale = { 1f, 1f, 0.5f, 0.5f };
    [Tooltip("동화 페이지 게이지 시간 배율 (0.5 = 1.5초 → 0.75초, 3.5초 → 1.75초). 0이면 바로 찬다")]
    [SerializeField, Min(0f)] private float _demoStoryScale = 0.5f;
    [Tooltip("동화 음성을 기다리는 방식. 안 기다림이면 게이지가 차는 대로 넘기고 다음 장 음성이 하던 말을 끊는다. 끝까지면 1장 약 15초")]
    [SerializeField] private BrushStoryScreen.VoiceWait _demoStoryVoice = BrushStoryScreen.VoiceWait.None;
    [Tooltip("측정을 쓰는 조건: 왕복 수 (평소 4번). 동화가 짧아져도 측정이 버려지지 않게 낮춘다")]
    [SerializeField, Min(0)] private int _demoMinSwings = 3;
    [Tooltip("측정을 쓰는 조건: 움직인 시간 (평소 4초)")]
    [SerializeField, Min(0f)] private float _demoMinMovingSec = 1.5f;
    [Tooltip("가입 화면에 미리 채울 보호자 이름 (시연 중에 글자를 치지 않게)")]
    [SerializeField] private string _demoGuardianName = "보호자";
    [SerializeField] private string _demoEmail = "DCU@brushy.app";
    [Tooltip("닉네임 화면에 미리 채울 닉네임")]
    [SerializeField] private string _demoNickname = "디쿠";

    private ScreenBase _current;
    private PlayerProfile _draft = new PlayerProfile();
    private PatientInfo _patient;
    private StickerRecord _newSticker;
    /// <summary>동화를 보호자 설정의 다시 재기로 열었는지 (끝나면 로비로. 아니면 환자 확인으로)</summary>
    private bool _storyRemeasure;
    /// <summary>치료 직후 스티커판이면 다음에 지도를 보여준다 (로비에서 연 스티커판은 로비로)</summary>
    private bool _mapAfterStickers;

    private static SaveData Data => SaveStore.Data;

    /// <summary>
    ///   시연용 빌드인지. 프로젝트 설정의 빌드 표식(Scripting Define Symbol) DEMO_BUILD로 정해서
    ///   씬을 건드리지 않고, 그 표식으로 빌드한 APK에 그대로 들어간다
    /// </summary>
    private static bool DemoMode
    {
      get
      {
#if DEMO_BUILD
        return true;
#else
        return false;
#endif
      }
    }

    private void Awake()
    {
      foreach (var screen in AllScreens())
      {
        screen.gameObject.SetActive(false);
      }
      _settings.gameObject.SetActive(false);
      _cameraFeed.SetActive(false);
    }

    private void Start()
    {
      Data.settings.ApplyAudio();
      ApplyDemoMode();

      _title.StartPressed += () =>
      {
        if (!Data.HasAccount && _consent != null && _signup != null)
        {
          _consent.Setup(Data.account);
          Show(_consent);
        }
        else
        {
          ShowAfterSignup();
        }
      };

      if (_consent != null && _signup != null)
      {
        _consent.BackPressed += () => Show(_title);
        _consent.Confirmed += () =>
        {
          _signup.Setup(SignupAccount());
          Show(_signup);
        };
        _signup.BackPressed += () =>
        {
          _consent.Setup(Data.account);
          Show(_consent);
        };
        _signup.Confirmed += (guardianName, email) =>
        {
          Data.account = new GuardianAccount
          {
            guardianName = guardianName,
            email = email,
            agreedPrivacy = true,
            agreedCamera = true,
            agreedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
          };
          SaveStore.Save();
          ShowAfterSignup();
        };
      }

      _ageSelect.BackPressed += () =>
      {
        if (_signup != null)
        {
          _signup.Setup(SignupAccount());
          Show(_signup);
        }
        else
        {
          Show(_title);
        }
      };
      _ageSelect.Confirmed += age =>
      {
        _draft.age = age;
        _characterSelect.Setup(_catalog.characters, _draft.characterId);
        Show(_characterSelect);
      };
      _characterSelect.BackPressed += ShowAgeSelect;
      _characterSelect.Confirmed += id =>
      {
        _draft.characterId = id;
        var nickname = DemoMode && string.IsNullOrEmpty(_draft.nickname) ? _demoNickname : _draft.nickname;
        _nickname.Setup(_catalog.FindCharacter(id), nickname);
        Show(_nickname);
      };
      _nickname.BackPressed += () => Show(_characterSelect);
      _nickname.Confirmed += nickname =>
      {
        _draft.nickname = nickname;
        Data.profile = _draft;
        _draft = new PlayerProfile();
        SaveStore.Save();
        ShowLobby();
      };

      _lobby.TreatPressed += () =>
      {
        // 처음 치료 시작이면 동화(세계관 + 양치 측정)부터. 동화 마지막 장 "아픈 친구들을 도와줄래요?" → 환자 확인으로 이어진다
        if (_story != null && !Data.brushStorySeen)
        {
          _storyRemeasure = false;
          _story.Setup(Data.profile.nickname, Data.profile.characterId, remeasure: false);
          Show(_story);
          return;
        }
        ShowPatientIntro();
      };
      _lobby.BookPressed += () =>
      {
        MarkSeen(ref Data.lastSeenCuredCount, Data.curedPatientIds.Count);
        _patientBook.Setup(_catalog, Data);
        Show(_patientBook);
      };
      _lobby.StickersPressed += () =>
      {
        if (_stickerSlot == StickerSlot.PartnerRoom && _partnerRoom != null)
        {
          _partnerRoom.Setup(Data);
          Show(_partnerRoom);
          return;
        }
        _mapAfterStickers = false;
        _stickers.Setup(Data, null);
        Show(_stickers);
      };
      _lobby.SettingsPressed += _settings.Open;
      if (_story != null)
      {
        _story.Finished += _ =>
        {
          if (_storyRemeasure)
          {
            ShowLobby();
            return;
          }
          Data.brushStorySeen = true;
          SaveStore.Save();
          ShowPatientIntro();
        };
        _settings.RemeasureRequested += () =>
        {
          _settings.Close();
          _storyRemeasure = true;
          _story.Setup(Data.profile.nickname, Data.profile.characterId, remeasure: true);
          Show(_story);
        };
      }
      _settings.ResetConfirmed += () =>
      {
        SaveStore.ResetAll();
        Data.settings.ApplyAudio();
        _draft = new PlayerProfile();
        Show(_title);
      };
      _patientBook.BackPressed += ShowLobby;

      _patientIntro.BackPressed += ShowLobby;
      _patientIntro.Confirmed += () => Show(_cameraReady);
      _cameraReady.BackPressed += ShowLobby;
      _cameraReady.Finished += () => Show(_loading);
      _loading.Finished += () =>
      {
        _brushing.Setup(_patient, Data.settings.zoneSeconds, _catalog.FindCharacter(Data.profile.characterId));
        _brushing.SetZoneOverrides(DemoMode ? _demoZoneSecondsByZone : null, DemoMode ? _demoZoneFxScale : null);
        Show(_brushing);
      };
      _brushing.QuitRequested += ShowLobby;
      _brushing.Completed += OnTreatmentComplete;
      // 치료 후: 양치 사진 액자 → 스티커판에서 도장 쾅 → 우주 항해 지도에서 새 발판 켜짐 → 로비
      _complete.Confirmed += () =>
      {
        if (_photoFrame != null)
        {
          _photoFrame.Setup(Data, _brushing.Photos, _catalog.FindCharacter(Data.profile.characterId));
          Show(_photoFrame);
          return;
        }
        ShowNewSticker();
      };
      if (_photoFrame != null)
      {
        _photoFrame.Confirmed += ShowNewSticker;
      }
      _stickers.BackPressed += () =>
      {
        if (!_mapAfterStickers)
        {
          ShowLobby();
          return;
        }
        _mapAfterStickers = false;
        ShowSpaceMap();
      };
      // 반짝 배지 버튼 자리는 우주 항해 지도가 맡는다 (배지 화면은 되돌릴 수 있게 꺼진 채로 남긴다)
      _lobby.BadgesPressed += () =>
      {
        if (_badgeSlot == BadgeSlot.SpaceMap)
        {
          ShowSpaceMap();
          return;
        }
        MarkSeen(ref Data.lastSeenBadgeCount, Data.badgeIds.Count);
        _badges.Setup(_catalog, Data, null);
        Show(_badges);
      };
      _spaceMap.BackPressed += () =>
      {
        // 데려온 로봇이 첫 양치로 충전됐으면 깨어나는 장면부터 보여준다
        if (_stickerSlot == StickerSlot.PartnerRoom && _partnerRoom != null && Data.PartnerReadyToWake)
        {
          _partnerRoom.Setup(Data);
          Show(_partnerRoom);
          return;
        }
        ShowLobby();
      };
      _badges.BackPressed += ShowLobby;
      if (_partnerRoom != null)
      {
        _partnerRoom.BackPressed += ShowLobby;
      }

      Show(_title);
    }

    private ScreenBase[] AllScreens() => Array.FindAll(new ScreenBase[]
    {
      _title, _consent, _signup, _ageSelect, _characterSelect, _nickname, _lobby, _patientBook, _patientIntro,
      _cameraReady, _loading, _brushing, _complete, _photoFrame, _stickers, _spaceMap, _badges, _partnerRoom, _story,
    }, s => s != null);

    /// <summary>
    ///   시연용이면 동화 게이지를 줄이고, 짧아진 측정도 버려지지 않게 측정 조건을 낮춘다.
    ///   양치 시간은 양치 화면을 열 때 바꾼다.
    /// </summary>
    private void ApplyDemoMode()
    {
      if (!DemoMode)
      {
        return;
      }
      if (_story != null)
      {
        _story.BrushSecScale = _demoStoryScale;
        _story.StoryVoice = _demoStoryVoice;
      }
      var hub = FindFirstObjectByType<BrushInputHub>(FindObjectsInactive.Include);
      if (hub != null)
      {
        hub.SetMeasureMinimum(_demoMinSwings, _demoMinMovingSec);
      }
      Debug.Log($"[BrushGame] 시연용: 구역별 {string.Join("/", _demoZoneSecondsByZone)}초 (연출 ×{string.Join("/", _demoZoneFxScale)}), 동화 게이지 ×{_demoStoryScale}, 동화 음성 {_demoStoryVoice}, 측정 조건 왕복 {_demoMinSwings}번·{_demoMinMovingSec}초");
    }

    /// <summary>가입 화면에 넣을 값. 시연용이고 아직 가입 전이면 미리 채운 이름·이메일 (버튼만 누르면 넘어가게)</summary>
    private GuardianAccount SignupAccount()
    {
      if (DemoMode && string.IsNullOrEmpty(Data.account?.guardianName))
      {
        return new GuardianAccount { guardianName = _demoGuardianName, email = _demoEmail };
      }
      return Data.account;
    }

    /// <summary>가입을 마친 뒤: 프로필이 있으면 로비, 없으면 프로필 만들기(나이 고르기)부터</summary>
    private void ShowAfterSignup()
    {
      if (Data.HasProfile)
      {
        ShowLobby();
      }
      else
      {
        ShowAgeSelect();
      }
    }

    /// <summary>이번 끼니의 환자 확인 (누른 시각 기준. 로비에 오래 있거나 동화를 보는 사이 끼니가 바뀔 수 있다)</summary>
    private void ShowPatientIntro()
    {
      var now = DateTime.Now;
      _patient = _catalog.PatientFor(Data, now);
      _patientIntro.Setup(_patient, SaveData.SlotAt(now));
      Show(_patientIntro);
    }

    private void ShowNewSticker()
    {
      _mapAfterStickers = true;
      _stickers.Setup(Data, _newSticker);
      Show(_stickers);
    }

    private void Show(ScreenBase screen)
    {
      if (_current != null)
      {
        _current.OnHide();
        _current.gameObject.SetActive(false);
      }
      _current = screen;
      // 앞 화면에서 하던 말·슥삭 소리는 끊는다 (새 화면이 OnShow에서 자기 말을 시작한다)
      SoundManager.StopVoice();
      SoundManager.SetBrushLoop(false);
      _cameraFeed.SetActive(screen == _cameraReady || screen == _brushing || screen == _story);
      PlayMusicFor(screen);
      screen.gameObject.SetActive(true);
      screen.OnShow();
    }

    /// <summary>양치 화면은 게임 배경음, 완료 화면은 배경음 없이 클리어 효과음, 나머지는 기본 배경음</summary>
    private void PlayMusicFor(ScreenBase screen)
    {
      if (screen == _brushing)
      {
        SoundManager.PlayGameplayMusic();
      }
      else if (screen == _complete)
      {
        SoundManager.StopMusic();
        SoundManager.PlayClear();
      }
      else
      {
        SoundManager.PlayMenuMusic();
      }
    }

    private void ShowAgeSelect()
    {
      _ageSelect.Setup(_catalog.ages, _draft.age);
      Show(_ageSelect);
    }

    private void ShowSpaceMap()
    {
      _spaceMap.Setup(_catalog, Data);
      Show(_spaceMap);
    }

    private void ShowLobby()
    {
      var character = _catalog.FindCharacter(Data.profile.characterId);
      var now = DateTime.Now;
      _lobby.Setup(Data, character, _catalog.PatientFor(Data, now), SaveData.SlotAt(now));
      // 파트너 방 자리면 버튼 글자는 파트너 이름 (이름이 없으면 씬에 적힌 "내 친구" 그대로)
      if (_stickerSlot == StickerSlot.PartnerRoom && Data.partnerAwake && !string.IsNullOrEmpty(Data.partnerName))
      {
        _lobby.SetStickerButtonLabel(Data.partnerName);
      }
      _lobby.SetNewMarks(BookHasNew(), StickerSlotHasNew(), BadgeSlotHasNew());
      Show(_lobby);
    }

    // ---------- 로비 버튼 NEW 표시 (그 화면에 들어가면 꺼진다) ----------

    /// <summary>환자 도감: 마지막으로 도감을 연 뒤 새 환자를 치료했을 때</summary>
    private static bool BookHasNew() => Data.curedPatientIds.Count > Data.lastSeenCuredCount;

    /// <summary>
    ///   스티커판 자리: 파트너 방이면 로봇이 창고에서 기다리거나(아직 안 데려옴), 깨울 차례이거나, 줄 밥이 있을 때.
    ///   스티커판이면 치료 뒤 바로 보여 주므로 표시하지 않는다.
    /// </summary>
    private bool StickerSlotHasNew()
    {
      if (_stickerSlot != StickerSlot.PartnerRoom || _partnerRoom == null)
      {
        return false;
      }
      return !Data.partnerBrought || Data.PartnerReadyToWake || Data.partnerAwake && Data.PartnerMealsLeft > 0;
    }

    /// <summary>배지 자리: 지도면 아직 켜지는 연출을 못 본 발판이 있을 때 (치료 중간에 껐을 때 등), 배지함이면 새 배지를 받았을 때</summary>
    private bool BadgeSlotHasNew()
    {
      if (_badgeSlot == BadgeSlot.SpaceMap)
      {
        return Data.TotalLitPads > Data.lastSeenLitPads;
      }
      return Data.badgeIds.Count > Data.lastSeenBadgeCount;
    }

    private static void MarkSeen(ref int seen, int count)
    {
      if (seen == count)
      {
        return;
      }
      seen = count;
      SaveStore.Save();
    }

    /// <summary>치료 기록: 스티커(같은 날 같은 끼니는 한 장), 도감, 치료 횟수, 새 배지</summary>
    private void OnTreatmentComplete()
    {
      var now = DateTime.Now;
      var date = SaveData.DateKey(now);
      var slot = SaveData.SlotAt(now);
      _newSticker = null;
      if (!Data.HasSticker(date, slot))
      {
        _newSticker = new StickerRecord { date = date, slot = slot, patientId = _patient.id };
        Data.stickers.Add(_newSticker);
      }
      if (!Data.curedPatientIds.Contains(_patient.id))
      {
        Data.curedPatientIds.Add(_patient.id);
      }
      Data.treatmentCount++;
      // 배지 화면은 지금 열지 않지만, 되돌릴 때를 위해 배지 기록은 계속 쌓아 둔다
      BadgeRules.Evaluate(_catalog, Data);
      SaveStore.Save();

      _complete.Setup(_patient);
      Show(_complete);
    }
  }
}
