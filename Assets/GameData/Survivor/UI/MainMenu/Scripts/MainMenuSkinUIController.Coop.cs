using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace MiningSimulator.Ores
{
    public sealed partial class MainMenuSkinUIController
    {
        GameObject roomPanel, roomChoices, roomLobby, roomResume;
        Button resume, decline;
        TMP_InputField invite, characterName;
        TMP_Text party;
        string nameError;
        TMP_Text roomStatus, roomCode;
        Button launch, copy, multiplayer;
        string lastStatus;

        TMP_InputField RoomInput(Image face, int inset, int size, int limit, bool numeric)
        {
            // Let TMP create its caret with the final text rect and viewport already assigned.
            face.gameObject.SetActive(false);
            var rect = face.rectTransform;
            var viewport = Box(rect, "Viewport", inset, 0, rect.rect.width - 2 * inset, rect.rect.height);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Label(viewport, "", 0, 0, viewport.rect.width, viewport.rect.height, size, Color.white, false);
            var r = text.rectTransform;
            r.pivot = new Vector2(.5f, .5f);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            text.enableAutoSizing = false;
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = numeric ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            var input = face.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = face;
            input.textViewport = viewport;
            input.textComponent = text;
            input.richText = false;
            input.characterLimit = limit;
            input.customCaretColor = true;
            input.caretColor = new Color32(108, 249, 229, 255);
            input.caretWidth = 3;
            input.selectionColor = new Color32(44, 165, 186, 140);
            if (numeric)
            {
                input.keyboardType = TouchScreenKeyboardType.NumberPad;
                input.onValidateInput = (_, _, ch) => ch >= '0' && ch <= '9' ? ch : '\0';
                text.characterSpacing = 5;
            }
            StoneSettings.Trim(face, Finish.Ink);
            input.onSelect.AddListener(_ => StoneSettings.Trim(face, Finish.Rune));
            input.onDeselect.AddListener(_ => StoneSettings.Trim(face, Finish.Ink));
            face.gameObject.SetActive(true);
            return input;
        }

        void BindRooms(GameMainMenu menu)
        {
            if (roomPanel) return;
            var pearl = new Color32(232, 249, 244, 255);
            var mint = new Color32(120, 245, 221, 255);
            Button Make(Transform p,string key,string title,int x,int y,int width,UnityAction click)
            {
                var face = Flat(p,key,x,y,width,80,Color.white);
                if (key != "ROOM_TITLE")
                {
                    Finish finish = key switch
                    {
                        "ROOM_START" or "ROOM_JOIN" or "ROOM_YES" => Finish.Brass,
                        "ROOM_WEB" or "ROOM_COPY" => Finish.Glass,
                        "ROOM_WIFI" => Finish.Instrument,
                        _ => Finish.Ink
                    };
                    StoneSettings.Trim(face, finish);
                }
                face.raycastTarget=true;
                var b=face.gameObject.AddComponent<Button>();
                b.targetGraphic=face;
                b.onClick.AddListener(click);
                if (key != "ROOM_TITLE")
                {
                    var colors = b.colors;
                    colors.highlightedColor = colors.selectedColor = new Color(1.3f, 1.3f, 1.3f);
                    colors.fadeDuration = .09f;
                    b.colors = colors;
                }
                var t=Localize(Label(face.transform,"",16,4,width-32,68,30,Color.white,true),key,title);
                t.alignment=TextAlignmentOptions.Center;
                if (key is "ROOM_WEB" or "ROOM_WIFI")
                {
                    bool web = key == "ROOM_WEB";
                    var glyph = Flat(face.transform, "Network", 24, 18, 44, 44, web ? mint : StoneSettings.Gold);
                    glyph.sprite = MakeSprite(key, 15, 15, (x,y) =>
                    {
                        int u = Mathf.Abs(x-7), v = Mathf.Abs(y-7);
                        int radius = u*u + v*v;
                        bool globe = radius <= 53 && (radius >= 39 || v == 0 || u == (v < 4 ? 3 : v < 6 ? 2 : 1));
                        bool network = (y >= 10 && (u == 3 || (u < 3 && (y == 10 || y == 14)))) ||
                            (u == 0 && y >= 7 && y <= 10) || (y == 7 && u <= 5) ||
                            (u == 5 && y >= 4 && y <= 7) ||
                            (y <= 4 && u >= 3 && (y == 0 || y == 4 || u == 3 || u == 7));
                        return (web ? globe : network) ? Color.white : Color.clear;
                    });
                    t.rectTransform.anchoredPosition = new Vector2(76,-4);
                    t.rectTransform.sizeDelta = new Vector2(width-92,68);
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                }
                return b;
            }
            multiplayer=Make(home.transform,"ROOM_TITLE","MULTIPLAYER",116,773,624,()=>{
                CoopRoom.Probe(menu);
                home.gameObject.SetActive(false);
                roomPanel.SetActive(true);
                roomPanel.transform.SetAsLastSibling();
                invite.text="";
                nameError=null;
                characterName.SetTextWithoutNotify(CoopRoom.SavedName);
                RefreshRoom();
                if (roomChoices.activeSelf)
                {
                    if (characterName.text.Length == 0) characterName.ActivateInputField();
                    else invite.ActivateInputField();
                }
                else if (roomResume.activeSelf) Focus(resume);
            });
            StylePartyButton();
            // A clear hit surface blocks the menu without tinting the forest or the avatar.
            var veil=Flat(frame,"Multiplayer",0,0,1920,1080,Color.clear);
            veil.raycastTarget=true;
            roomPanel=veil.gameObject;
            var panel=Flat(veil.transform,"Twin gates",56,64,920,952,Color.white);
            panel.sprite=Resources.Load<Sprite>("RoomGates");
            var p=panel.transform;
            TMP_Text Line(Transform parent,int y,int size,Color color)
            {
                var t=Label(parent,"",62,y,796,74,size,color,false);
                t.alignment=TextAlignmentOptions.Center;
                return t;
            }
            var title = Localize(Label(p,"",175,78,570,92,52,StoneSettings.Gold,true),"ROOM_TITLE","MULTIPLAYER");
            title.alignment = TextAlignmentOptions.Center;
            Localize(Line(p,249,23,pearl),"ROOM_HINT","Two players • Separate run • No solo progress saved");
            roomChoices=Box(p,"Create or join",0,0,920,774).gameObject;
            var choices=roomChoices.transform;
            var caption=Localize(Label(choices,"",80,344,238,76,27,mint,false),
                "ROOM_NAME","Character name");
            caption.alignment=TextAlignmentOptions.MidlineLeft;
            var nameField=Flat(choices,"Character name",318,344,522,76,new Color(.04f,.09f,.11f));
            nameField.raycastTarget=true;
            characterName=RoomInput(nameField,16,32,CoopRoom.NameLimit,false);
            characterName.onValueChanged.AddListener(_=>nameError=null);
            characterName.onEndEdit.AddListener(_=>RememberName(false));
            void Connect(bool online,string code=null)
            {
                if(!RememberName(true))return;
                var session=CoopRoom.Open(menu,online,code);
                session.NameFont=characterName.textComponent.font;
                session.SetAppearance(collection,skins);
                party.text=session.LocalName;
            }
            Make(choices,"ROOM_WEB","Host online",80,466,365,()=>Connect(true));
            Make(choices,"ROOM_WIFI","Host LAN",475,466,365,()=>Connect(false));
            Flat(choices, "Divider", 80, 585, 760, 2, new Color32(106,184,195,110));
            Localize(Label(choices,"",80,607,750,50,27,mint,false),"ROOM_ENTER","Enter room number");
            var field=Flat(choices,"Room number",80,668,480,80,new Color(.04f,.09f,.11f));
            field.raycastTarget=true;
            invite=RoomInput(field,14,36,20,true);
            Make(choices,"ROOM_JOIN","Join",578,668,262,()=>{
                if(invite.text.Length>0)Connect(invite.text.Length!=6,invite.text);
                else invite.ActivateInputField();
            });
            roomResume=Box(p,"Return to match",0,0,920,600).gameObject;
            Localize(Line(roomResume.transform,415,32,Color.white),"ROOM_REJOIN","Rejoin your match in progress?");
            resume=Make(roomResume.transform,"ROOM_YES","Rejoin",80,586,365,()=>{
                var current=CoopRoom.Current;
                if(!current)return;
                current.SetAppearance(collection,skins);
                current.NameFont=characterName.textComponent.font;
                current.RequestReturn(menu);
            });
            decline=Make(roomResume.transform,"ROOM_NO","No",475,586,365,()=>{
                if(CoopRoom.Current){CoopRoom.Current.Forget();CoopRoom.Current.Close();}
                RefreshRoom();
            });
            roomLobby=Box(p,"Lobby",0,0,920,600).gameObject;
            party=Line(roomLobby.transform,334,31,pearl);
            var codePlate = Flat(roomLobby.transform,"Invitation",134,428,652,108,Color.white);
            StoneSettings.Trim(codePlate,Finish.Rune);
            party.richText=false;
            roomCode=Line(roomLobby.transform,445,50,StoneSettings.Gold);
            copy=Make(roomLobby.transform,"ROOM_COPY","Copy code",80,586,365,()=>GUIUtility.systemCopyBuffer=roomCode.text);
            launch=Make(roomLobby.transform,"ROOM_START","Start",475,586,365,()=>CoopRoom.Current?.Launch());
            roomStatus=Line(p,741,23,pearl);
            Make(p,"MENU_BACK","Back",320,802,280,CloseRooms);
            roomPanel.SetActive(false);
        }

        bool RememberName(bool required)
        {
            if (CoopRoom.Playing) return false;
            string name=CoopRoom.CleanName(characterName.text);
            if(name==null)
            {
                if(required || characterName.text.Length>0) nameError="ROOM_NAME_INVALID";
                if(required)characterName.ActivateInputField();
                return false;
            }
            characterName.SetTextWithoutNotify(name);
            nameError=CoopRoom.SaveName(name)?null:"ROOM_NAME_SAVE_ERROR";
            return nameError==null;
        }

        void RefreshRoom()
        {
            var room=CoopRoom.Current;
            bool pending=room&&!room.Failed;
            roomChoices.SetActive(!pending);
            bool away=pending && room.Away;
            roomResume.SetActive(away);
            resume.interactable=decline.interactable=away && !room.Waiting;
            roomLobby.SetActive(pending && !away);
            string key=nameError??(room?room.Status:null);
            if(lastStatus!=key)
            {
                lastStatus=key;
                if(pending && room.Connected) party.text=room.LocalName+"   +   "+room.PartnerName;
                if(key!=null) Localize(roomStatus,key,"");
                else { var binding=roomStatus.GetComponent<Lean.Localization.LeanLocalizedTextMeshProUGUI>();
                    if(binding) binding.TranslationName="";
                    roomStatus.text=""; }
            }
            if(!pending)return;
            var code = room.Code ?? "";
            if (roomCode.text != code) roomCode.text = code;
            copy.interactable=roomCode.text.Length>0;
            launch.interactable=room.CanStart;
        }

        void CloseRooms()
        {
            if(CoopRoom.Playing)return;
            if(roomChoices.activeSelf) RememberName(false);
            if(CoopRoom.Current && (!CoopRoom.Current.Away || CoopRoom.Current.Waiting))CoopRoom.Current.Close();
            roomPanel.SetActive(false);
            home.gameObject.SetActive(true);
            Focus(multiplayer);
        }
    }
}