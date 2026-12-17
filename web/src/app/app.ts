import { Component } from '@angular/core';
import { StoryList } from './stories/story-list';

@Component({
  selector: 'app-root',
  imports: [StoryList],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {}
