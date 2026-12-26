// Each frame is a scripted rehearsal, with no persistent records or live integrations.
const frames = [
  ['Draft','Manager','Log leaking AC at site 2','No contact yet'],
  ['New','Manager','Triage · High priority, HVAC','Leak reported by phone'],
  ['Triaged','Manager','Book Asha · Mon 09:00','Callback promised by 09:00'],
  ['Scheduled','Asha','Start travel','Monday visit confirmed'],
  ['Scheduled','Asha','Arrive and start work','Technician on the way'],
  ['In progress','Asha','Request return · faulty valve','Inspection underway'],
  ['Waiting','Warehouse','Reserve one valve','Return needed for valve replacement'],
  ['Waiting','Manager','Book Asha · Tue 10:00','Part available, time pending'],
  ['Scheduled','Asha','Start return trip','Tuesday visit confirmed'],
  ['Scheduled','Asha','Arrive for repair','Technician on the way'],
  ['In progress','Asha','Install valve · log 45 min and sign-off','Repair underway'],
  ['In progress','Manager','Verify notes and resolve','Repair signed off'],
  ['Resolved','Manager','Close reviewed ticket','Repair verified'],
  ['Closed','Accountant','Issue one invoice · ₹1,180','Work complete'],
  ['Closed','Accountant','Record ₹500 received','Invoice INV-41 shared'],
  ['Closed','Accountant',null,'Receipt shared · ₹680 outstanding']
]
const due = ['Mon 08:30','Mon 08:40','Mon 09:00','Mon 09:00','Mon 09:15','Mon 10:00',
  'Mon 14:00','Mon 16:00','Tue 10:00','Tue 10:15','Tue 11:00','Tue 12:00',
  'Tue 13:00','Tue 16:00','Tue 17:00','Fri 17:00']
let step = 0
const tabs = [...document.querySelectorAll('nav button')]
const view = document.querySelector('#view')
function destination() {
  if ([2,7].includes(step)) return 1
  return [3,4,5,8,9,10].includes(step) ? 2 : 0
}
function render(tab = destination()) {
  tabs.forEach((button,i) => button.setAttribute('aria-pressed',i === tab))
  const [status,owner,action,message] = frames[step]
  const next = destination()
  const label = tab === next ? action : 'Open ' + tabs[next].textContent
  const control = label ? '<button class="action">'+label+' →</button>' : '<b>Follow up on ₹680 by Friday</b>'
  const first = step >= 3
  const second = step >= 8
  const history = frames.slice(0,step).map((f,i)=>'<li>'+due[i]+' · '+f[1]+'<br>'+f[2]+'</li>').reverse().join('')
  const site = 'Lotus Dental · Site 2 · 14 Lake Road'
  const title = '<p>OPERATIONS &nbsp; / &nbsp; '+(step?'SG-1042':'INTAKE')+'</p><h1>Leaking AC in reception</h1><div class="row"><span class="tag">'+status+'</span>'+site+'</div>'
  const ticket = '<div class="grid"><article><h2>Next action · '+owner+'</h2>'+due[step]+' IST'+
    (status==='Waiting'?'<p>Faulty valve · Manager review Mon 16:00</p>':'')+control+
    '<hr><h2>Last customer update</h2>'+message+'</article><article><h2>Job summary</h2>'+
    Number(step>0)+' ticket · '+(Number(first)+Number(second))+' visits · '+Number(step>=14)+' invoice<p>'+
    (step>=11?'Valve installed · 75 min total':step>=7?'1 valve reserved':'No parts used')+'</p>'+
    (step>=13?'Labour ₹600 + valve ₹400 + illustrative GST ₹180':'')+
    (step>=14?'<p>INV-41 · Balance ₹'+(step===15?'680':'1,180')+'</p>':'')+'</article></div>'+
    '<article><h2>Activity</h2>'+(history?'<ol>'+history+'</ol>':'Awaiting intake')+'</article>'
  const slots = ['Mon 09:00 – 10:00','Tue 10:00 – 11:00'].map((time,i)=>
    '<div class="slot">'+time+'<br><b>'+((i?second:first)?'SG-1042 · '+(i?'Repair':'Inspection'):'Available')+'</b></div>').join('')
  const calendar = '<article><h2>Asha Patel · HVAC · Central</h2>Week of 8 June · IST'+slots+
    '<p>Ravi · Unavailable on leave</p>'+control+'</article>'
  const visit = ['Booked','En route','On site']
  const phone = '<article class="phone"><h2>Asha’s agenda</h2>'+(first?
    (second?'Tue 10:00 · Visit 2':'Mon 09:00 · Visit 1')+'<div class="slot">'+
    (step>=11?'Completed':step>=6&&!second?'Follow-up needed':visit[step-(second?8:3)])+'</div>'+
    site+'<p>Contact Maya at reception. Use side entrance.</p>'+
    (second?'Fit reserved valve and test for leaks.':'Inspect AC leak · 30 min diagnosis'):'No visits assigned')+control+'</article>'
  view.innerHTML = title + [ticket,calendar,phone][tab]
  const button = view.querySelector('button')
  if (button) button.onclick = () => {
    if (tab === next) step++
    render()
    tabs[destination()].focus()
  }
}
tabs.forEach((button,i)=>button.onclick=()=>render(i))
document.querySelector('#reset').onclick=()=>{step=0;render()}
render()
