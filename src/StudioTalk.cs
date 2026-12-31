#if PAW_CARD_LAB
using System;
using System.Drawing;
using System.Windows.Forms;
using Status=CompanionTalk.Status;

sealed partial class StudioWindow
{
    internal event Action<string,int> TalkChange;
    internal event Action<string,string,string> CheckTalk;
    TextBox[] talkFields;
    bool confirmForget;

    string Speech(string variants){return variants.Split('|')[current.Lang];}
    string TalkTitle {get{return Speech("AI 说话|AI 說話|AI speech|AI のひとこと|AI 말풍선");}}
    string TalkSummary {get{
        return current.TalkOn?Speech("定时文字气泡 · 已开启|定時文字氣泡 · 已開啟|Text bubbles · On|吹き出し · オン|말풍선 · 켜짐"):
            Speech("文字气泡 · 已关闭|文字氣泡 · 已關閉|Text bubbles · Off|吹き出し · オフ|말풍선 · 꺼짐");
    }}
    string TalkTimerNote {get{return Speech("收起 Studio 后才开始计时。暂停陪伴或锁屏会重置计时。|收起 Studio 後才開始計時。暫停陪伴或鎖定螢幕會重設計時。|The timer starts when you hide Studio. Pausing or locking the screen resets it.|Studio を閉じると計測開始。一時停止や画面ロックでリセットされます。|Studio를 숨기면 시간이 흐르기 시작해요. 일시 정지나 화면 잠금 시 초기화돼요.");}}
    string TalkTryNote {get{return Speech("试说不改变定时开关。每次发送一个请求，可能收费。|試說不會變更定時開關。每次傳送一個請求，可能收費。|Each preview sends one potentially billable request. The switch stays as set.|お試しは設定を変えず、1 回だけ送信します。料金がかかる場合があります。|미리보기는 자동 설정을 바꾸지 않아요. 요청 1회에 요금이 부과될 수 있어요.");}}
    string TalkCancelLabel {get{return Speech("取消|取消|Cancel|キャンセル|취소");}}
    bool HasTalkSample {get{return current.TalkStatus==Status.Connected&&!String.IsNullOrEmpty(current.TalkSample);}}
    string TalkNotice(){
        switch(current.TalkStatus){
            case Status.Invalid:return Speech("请检查地址、模型和密钥。地址需使用 HTTPS。|請檢查網址、模型及金鑰。網址須使用 HTTPS。|Check the HTTPS address, model and key.|HTTPS の URL、モデル、キーを確認してください。|HTTPS 주소, 모델과 키를 확인하세요.");
            case Status.Checking:if(current.TalkReady)return Speech("正在试说，最长等待 60 秒…|正在試說，最多等候 60 秒…|Requesting a preview… This may take up to 60 seconds.|お試し中です。最大 60 秒かかります…|미리보기를 요청했어요. 최대 60초 걸려요…");
                return Speech("正在检测连接…|正在檢測連線…|Checking your connection…|接続を確認中…|연결 확인 중…");
            case Status.Connected:if(HasTalkSample)return Speech("试说成功|試說成功|Preview received|お試し成功|미리보기 성공");
                return Speech("连接成功。开启后，伙伴才会定时说话。|連線成功。開啟後，夥伴才會定時說話。|Connected. Automatic speech is still off.|接続しました。自動表示はまだオフです。|연결 완료. 자동 말풍선은 아직 꺼져 있어요.");
            case Status.Auth:return Speech("授权失败，请检查密钥和模型访问权限。|授權失敗，請檢查金鑰及模型權限。|Access denied. Check the key and model permissions.|キーとモデルの権限を確認してください。|키와 모델 권한을 확인하세요.");
            case Status.Quota:return Speech("接口额度不足，请检查余额。|介面額度不足，請檢查餘額。|Quota exhausted. Check your balance with the provider.|利用枠を超えました。残高を確認してください。|한도가 초과됐어요. 잔액을 확인하세요.");
            case Status.Timeout:return Speech("请求超时，请检查网络或稍后重试。|請求逾時，請檢查網路或稍後再試。|Request timed out. Check your connection or try again later.|タイムアウトしました。接続を確認して再度お試しください。|요청 시간이 초과됐어요. 연결을 확인하거나 잠시 후 다시 시도하세요.");
            case Status.NotFound:return Speech("找不到接口或模型（404），请检查地址和模型 ID。|找不到介面或模型（404），請檢查網址和模型 ID。|Endpoint or model not found (404). Check the URL and model ID.|接続先またはモデルが見つかりません（404）。URL とモデル ID を確認してください。|주소나 모델을 찾지 못했어요(404). URL과 모델 ID를 확인하세요.");
            case Status.Unusable:return Speech("已收到回复，但没有可显示的短句。请检查模型的文字输出。|已收到回覆，但沒有可顯示的短句。請檢查模型的文字輸出。|The reply had no displayable text. Check the model’s text output.|応答に表示できる文がありません。モデルのテキスト出力を確認してください。|응답에 표시할 문장이 없어요. 모델의 텍스트 출력을 확인하세요.");
            case Status.Busy:return Speech("接口繁忙，请稍后再试。|介面忙碌，請稍後再試。|Rate limited. Please try again later.|混雑しています。しばらくお待ちください。|잠시 후 다시 시도하세요.");
            case Status.Storage:return Speech("无法读取或保存设置，请检查本机文件权限。|無法讀取或儲存設定，請檢查本機檔案權限。|Check local file permissions. Settings could not be saved or read.|設定ファイルの権限を確認してください。|설정을 읽거나 저장할 수 없어요. 파일 권한을 확인하세요.");
            case Status.Unavailable:return Speech("气泡暂不可用，已停止调用。请检查系统和防干扰设置。|氣泡暫時無法顯示，已停止呼叫。請檢查系統及防干擾設定。|Calls stopped. Check system and privacy settings.|表示できないため停止しました。システムとプライバシー設定をご確認ください。|말풍선을 표시할 수 없어 중지했어요. 시스템 및 개인 정보 설정을 확인하세요.");
            case Status.Stopped:return Speech("连续三次请求失败，已自动关闭。|連續三次請求失敗，已自動關閉。|Switched off after three failed requests.|3 回続けて失敗したため停止しました。|요청이 세 번 실패해 자동으로 꺼졌어요.");
            case Status.Failed:return Speech("未收到有效回复，请检查接口地址与模型。|未收到有效回覆，請檢查介面網址與模型。|No valid reply. Check the endpoint and model.|応答がありません。URL とモデルを確認してください。|응답을 받지 못했어요. 주소와 모델을 확인하세요.");
            default:return "";
        }
    }

    void ClearTalkEditors(){
        if(talkFields==null)return;
        foreach(var field in talkFields){
            field.Clear();field.ClearUndo();field.Dispose();
        }
        talkFields=null;
    }
    void LeaveTalk(){
        confirmForget=false;
        ClearTalkEditors();
        if(current==null)return;
        if(current.TalkStatus==Status.Checking){
            if(TalkChange!=null)TalkChange("talkCancel",0);
        }else if(!String.IsNullOrEmpty(current.TalkSample)){
            current.TalkSample="";
            current.TalkStatus=Status.None;
            if(TalkChange!=null)TalkChange("talkClear",0);
        }
    }
    void MakeTalkEditors(){
        if(talkFields!=null)return;
        talkFields=new TextBox[3];
        for(int i=0;i<3;i++){
            var field=new TextBox{
                Visible=false,BorderStyle=BorderStyle.None,AutoCompleteMode=AutoCompleteMode.None,
                MaxLength=i==1?128:512,UseSystemPasswordChar=i==2,
                BackColor=Color.White,ForeColor=ink,TabIndex=i,TabStop=true,
                AccessibleName=i==0?Speech("接口地址|介面網址|Endpoint|接続先|주소"):
                    i==1?Speech("模型名称|模型名稱|Model|モデル|모델"):Speech("API 密钥|API 金鑰|API key|API キー|API 키")
            };
            talkFields[i]=field;
            field.Enter+=delegate{focus=-1;Invalidate();};
            field.Leave+=delegate{Invalidate();};
            Controls.Add(field);
        }
        talkFields[0].TextChanged+=delegate{
            // Changing the destination also invalidates a not-yet-tested key.
            if(talkFields!=null&&talkFields[2].TextLength>0){talkFields[2].Clear();talkFields[2].ClearUndo();}
        };
    }
    bool TalkTyping(){
        if(talkFields!=null)foreach(var box in talkFields)if(box.Focused)return true;
        return false;
    }
    bool TalkEditorKey(ref Message msg,Keys key){
        if(key==Keys.Escape){Focus();return true;}
        if(key==Keys.Tab||key==(Keys.Shift|Keys.Tab)||key==Keys.Enter){
            int index=Array.FindIndex(talkFields,t=>t.Focused)+(key==Keys.Tab||key==Keys.Enter?1:-1);
            if(index>=0&&index<3)talkFields[index].Focus();
            else{Focus();focus=zones.FindIndex(z=>z.Tag==(index<0?"prefBack":"talkCheck"));Invalidate();}
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }

    bool TalkCommand(string key,int id){
        if(key=="talkField"){
            if(talkFields!=null&&id>=0&&id<3)talkFields[id].Focus();
            return true;
        }
        if(key=="talkCheck"){
            if(talkFields==null||current.TalkReady||current.TalkStatus==Status.Checking||CheckTalk==null)return true;
            var box=talkFields[2];
            string secret=box.Text;
            box.Clear();box.ClearUndo();
            focus=-1;Focus();
            CheckTalk(talkFields[0].Text,talkFields[1].Text,secret);
            return true;
        }
        if(key=="talkTry"){
            if(!current.TalkReady||current.TalkStatus==Status.Checking||TalkChange==null)return true;
            confirmForget=false;
            TalkChange("talkTry",0);
            Invalidate();
            return true;
        }
        if(key!="talkCancel"&&key!="talkForget"&&key!="talkOn"&&key!="talkHold"&&key!="talkInterval")return false;
        if(key=="talkForget"&&!confirmForget){confirmForget=true;Invalidate();return true;}
        confirmForget=false;
        if(TalkChange!=null)TalkChange(key,id);
        Invalidate();
        return true;
    }

    void TalkInput(Graphics g,int i,float top,string hint,bool checking){
        var field=talkFields[i];
        var box=R(Px,top+29,Pw,40);
        Write(g,field.AccessibleName,R(Px,top,117,27),13.5f,ink,true,true);
        Write(g,hint,R(Px+118,top,Pw-118,27),12,muted,false,true);
        FillRound(g,box,11,Color.White,field.Focused?accent:line,1.25f);
        field.Font=TypeFace(14*dpi,false);
        field.Bounds=new Rectangle((int)((Px+12)*dpi),(int)((box.Top+20)*dpi)-field.PreferredHeight/2,
                                   (int)((Pw-24)*dpi),field.PreferredHeight);
        field.Enabled=!checking;
        field.Visible=true;
        if(!checking)AddZone(box,"talkField",i,field.AccessibleName);
    }

    void TalkPane(Graphics g){
        bool checking=current.TalkStatus==Status.Checking;
        if(!current.TalkReady){
            SettingTitle(g,148,Speech("让伙伴偶尔说句话|讓夥伴偶爾說句話|An occasional thought from your companion|たまに仲間がひとこと|가끔 친구의 한마디를 들어요"));
            SettingNote(g,179,Speech("对话只包含内置角色、语言和固定提示，不读取窗口标题。|對話只包含內建角色、語言及固定提示，不讀取視窗標題。|Prompts use a built-in role and language. No window titles.|内蔵の役割、言語、定型文のみ送信。ウィンドウ名は読みません。|기본 역할, 언어, 고정 문구만 보내요. 창 제목은 읽지 않아요."));
            MakeTalkEditors();
            TalkInput(g,0,219,"https://…/v1  ·  /chat/completions",checking);
            TalkInput(g,1,302,Speech("填写服务商提供的模型 ID|填寫服務商提供的模型 ID|Model ID from your provider|提供元のモデル ID|제공업체의 모델 ID"),checking);
            TalkInput(g,2,385,Speech("用当前 Windows 账户加密保存在本机|以目前的 Windows 帳號加密儲存在本機|Encrypted locally for this Windows account|Windows アカウントで暗号化し端末に保存|이 Windows 계정으로 암호화해 PC에 저장해요"),checking);
            SettingNote(g,465,TalkNotice(),!checking);
            Divider(g,Px,507,Px+Pw);
            SettingNote(g,522,Speech("仅连接信任的服务。检测会发送一次请求，可能产生费用。|只連接信任的服務。檢測將傳送一次請求，可能產生費用。|Use a trusted provider. Testing sends one potentially billable request.|信頼できる接続先のみ。テストは 1 回の通信で料金がかかる場合があります。|신뢰하는 서비스만 사용하세요. 테스트 요청 1회에 요금이 들 수 있어요."));
            if(current.TalkStatus==Status.Storage)
                PrefPill(g,R(Px,566,170,40),ForgetLabel(),"talkForget",0,false);
            else SettingNoteSmall(g,Speech("检测成功后仍保持关闭|檢測成功後仍保持關閉|Stays off after testing|テスト後もオフです|테스트 후에도 꺼져 있어요"));
            PrefPill(g,R(Px+312,561,192,45),checking?TalkCancelLabel:
                Speech("检测并保存|檢測並儲存|Test and save|テストして保存|테스트 후 저장"),checking?"talkCancel":"talkCheck",0,true);
            return;
        }

        SettingRow(g,148,Speech("定时显示文字气泡|定時顯示文字氣泡|Automatic text bubbles|定期的に吹き出しを表示|자동 말풍선 표시"),
            "talkOn",current.TalkOn,Speech("开启后会定时联网，服务商可能按次收费。|開啟後會定時連線，服務商可能按次收費。|Sends regular requests. Your provider may charge for each one.|定期的に通信します。利用料金がかかる場合があります。|주기적으로 연결하며 요청마다 요금이 부과될 수 있어요."));
        string[] minutes=words.Split("1 分钟/5 分钟/10 分钟/30 分钟|1 分鐘/5 分鐘/10 分鐘/30 分鐘|1 min/5 min/10 min/30 min|1 分/5 分/10 分/30 分|1분/5분/10분/30분");
        SettingTitle(g,224,Speech("说话间隔|說話間隔|Time between messages|表示間隔|말풍선 간격"));
        Bar(g,R(Px,261,Pw,42),minutes,Array.IndexOf(CompanionTalk.Intervals,current.TalkInterval),"talkInterval",13);
        SettingTitle(g,319,Speech("气泡停留时间|氣泡停留時間|Bubble duration|表示時間|표시 시간"));
        Bar(g,R(Px,356,Pw,42),words.Split("3 秒/5 秒/8 秒/15 秒|3 秒/5 秒/8 秒/15 秒|3 s/5 s/8 s/15 s|3 秒/5 秒/8 秒/15 秒|3초/5초/8초/15초"),
            Array.IndexOf(CompanionTalk.Durations,current.TalkHold),"talkHold",13);
        SettingNote(g,403,TalkTimerNote);
        SettingNote(g,429,TalkTryNote);
        Divider(g,Px,464,Px+Pw);
        Write(g,current.TalkHost,R(Px,472,206,29),15,ink,true,true);
        Write(g,current.TalkModel,R(Px,499,206,27),13,muted,false,true);
        PrefPill(g,R(Px+218,478,120,42),checking?TalkCancelLabel:
            Speech("立即试说|立即試說|Try now|今すぐ試す|지금 미리보기"),checking?"talkCancel":"talkTry",0,true);
        PrefPill(g,R(Px+350,478,154,42),ForgetLabel(),"talkForget",0,false);
        if(HasTalkSample){
            FillRound(g,R(Px,534,Pw,82),14,peach,Color.Transparent,0);
            Write(g,TalkNotice(),R(Px+15,540,Pw-30,22),12.5f,accentInk,true,true);
            // Preserve the literal reply, wrapping longer lines within the sheet.
            using(var brush=new SolidBrush(ink))
            using(var format=new StringFormat(StringFormatFlags.LineLimit){LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})
                g.DrawString(current.TalkSample,TypeFace(14,false),brush,R(Px+15,562,Pw-30,48),format);
        }else SettingNote(g,561,TalkNotice(),!checking&&current.TalkStatus!=Status.Connected);
    }
    void SettingNoteSmall(Graphics g,string label){Write(g,label,R(Px,562,297,43),12.5f,muted,false,true);}
    string ForgetLabel(){
        return confirmForget?Speech("确认清除密钥|確認清除金鑰|Confirm removal|削除を確定|삭제 확인"):
            Speech("忘记连接|忘記連線|Forget connection|接続を削除|연결 삭제");
    }
}
#endif
